# Endpoints públicos de firma (`/api/docsigner/firma-publica/{id}`)

Son independientes; no cambian `/api/docsigner/solicitud/*` ni `/Gestion/*`. Razón: los endpoints de consulta (`solicitud/unico/{guid}/sin-documento`) exponen identificación, correo, celular, `SignUuid`, tramas del gestor documental y la firma exige que el cliente reenvíe esos datos para firmar. Aquí el navegador solo recibe datos enmascarados y envía únicamente su decisión; el resto se toma de la solicitud almacenada y se delega en `FirmarSolicitudManejador` / `RechazarSolicitudManejador`. La firma con `.p12` (abajo) es la excepción: se calcula en DocSigner.

`{id}` es el `Id` de la solicitud original (el del enlace). Estado deducido: existe una fila hija (`IdDependiente = id`) Firmado, Rechazado o Cancelado → `Firmada`/`Rechazada`/`Anulada`; si no, la original: `Guardado/Enviado` y `SolicitudValida = 0` → `Vencida` si pasó `FechaVigencia` (hora de Ecuador) o `Pendiente`; otro caso → `NoDisponible`. Maestras o GUID desconocidos → 404.

Si `{id}` es el de un firmante por turnos (`SolicitudDetalle` original) se atiende con `FirmaPublicaTurnoManejador`: la consulta agrega `turno` y `totalFirmantes`, existe el estado `EnEspera` (todavía no le toca: sin documentos ni acciones) y no se admite firma con `.p12`. Ver `FIRMA_TURNOS.md`.

| Método | Ruta | Respuesta |
|---|---|---|
| GET | `/{id}` | `{ id, estado, entidad, nombreFirmante, identificacionEnmascarada, emailEnmascarado, fechaVigencia, fechaResultado, motivoRechazo, requiereOtp, puedeFirmar, permiteFirmaProveedor, permiteFirmaP12, documentos[{id,nombre,extension}] }` (`Cache-Control: no-store`) |
| GET | `/{id}/documentos/{docId}[?descargar=true]` | PDF en línea o adjunto; 404 si el documento no es de esa solicitud (original si está pendiente, firmado si está firmada) |
| POST | `/{id}/firmar` `{aceptaTerminos, otp?}` | `{ estado:"Firmada", fechaResultado, mensaje }`; 400 sin aceptación, OTP inválido (si la entidad lo exige) o estado no firmable; 404; 503 firma en curso. Reintentar sobre una ya firmada devuelve el resultado previo |
| POST | `/{id}/firmar-p12` multipart `certificado`, `clave`, `aceptaTerminos` | igual que `/firmar`; 400 si la entidad no lo permite o el certificado no sirve (mensaje en `mensaje`); 429 tras 10 intentos por minuto desde una IP |
| POST | `/{id}/rechazar` `{motivo}` | `{ estado:"Rechazada", ... }`; motivo obligatorio ≤ 300; solo si está pendiente |

OTP: `requiereOtp = Entidad.Otp == 1`; entonces se usa la credencial `ECLISOFTAUTENTICACIONOTP` y el código recibido se guarda en `Solicitud.Usuario`. **El backend no verifica ese código**: el OTP que se envía a Eclisoft sale de la credencial y `generar-otp` se invoca dentro de la propia firma. No existe, por tanto, un endpoint de reenvío de OTP previo a firmar.

Seguridad: sin autenticación, el GUID del enlace (no adivinable) y la vigencia son la única protección. Recomendado a futuro: limitar intentos por IP, token de un solo uso o verificación del OTP real antes de firmar, caducidad corta del enlace.

## Firma con certificado propio (`.p12` / `.pfx`)

**Activarla:** en la entidad, campo *Cómo puede firmar el cliente* (`MetodoFirma`): `Proveedor` (por defecto, solo Eclisoft), `CertificadoP12` o `Ambos`. No aplica a solicitudes maestras ni de firma masiva, ni usa el OTP de la entidad.

**Qué se comprueba antes de firmar:** clave correcta; certificado de firma con clave privada; vigente; la identificación del titular coincide con la de la solicitud (extensión `<OID de la certificadora>.3.1` o `.3.11`, o `serialNumber` del sujeto; un RUC de persona natural acepta la cédula); emitido por una certificadora aceptada; no revocado.

**Qué se guarda:** el PDF firmado y, en `Solicitud.SignUuid`, `P12-{huella del certificado}`. El archivo `.p12` y la clave no se guardan ni se escriben en el log.

**Configuración (sección `FirmaP12`):**

| Clave | Por defecto | Uso |
|---|---|---|
| `ExigirCadenaConfiable` | `true` | Exige que el certificado venga de una certificadora de la carpeta. `appsettings.Development.json` lo pone en `false` para probar con certificados propios. **No desactivar fuera de desarrollo:** cualquiera podría fabricar un certificado con la cédula de otra persona. |
| `ComprobarRevocacion` | `true` | Consulta CRL/OCSP; el servidor necesita salida a internet. |
| `RutaCertificadosConfiables` | `certificados-confiables` | Carpeta con los certificados raíz **e intermedios** (`.cer`, `.crt`, `.pem`) de las certificadoras aceptadas, tomados de sus sitios oficiales. Relativa a la carpeta de la API; en producción conviene una ruta absoluta fuera del despliegue. |

En producción, **sin certificados en esa carpeta la firma con `.p12` se rechaza siempre**.

**Límites:**
- Un PDF que ya contiene una firma electrónica se rechaza: PDFsharp reescribe el archivo y la invalidaría.
- La firma es CMS SHA-256 sin sello de tiempo de una autoridad (TSA) ni datos de validación a largo plazo.
- `PosicionFirma` de la entidad se interpreta como `x, y, ancho, alto` desde la esquina inferior izquierda de la última página.
