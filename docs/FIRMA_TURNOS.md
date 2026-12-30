# Firma por turnos

Varias personas (1 a 10) firman los mismos PDF (1 a 10) una después de otra. Equivale al «Envío de solicitudes masivas» del portal interno anterior. En el menú y en las pantallas aparece como «Firma masiva»; no confundir con el módulo `FirmaMasiva` (carga desde Excel).

## Recorrido

1. Un administrador elige entidad, PDF y firmantes en orden; opcionalmente código, correos a notificar y la firma de la empresa (`.p12`).
2. A cada PDF se le agrega una página en blanco (ahí se estampan las firmas). Solo el primer firmante recibe correo.
3. Cada firmante usa la misma página `/firmar/:guid`. Al firmar, el siguiente recibe el PDF con las firmas anteriores y su correo.
4. Cuando firman todos se aplica el sello (si se pidió) y el documento final se envía a los firmantes, a quien lo envió y a los correos a notificar.
5. Si alguien rechaza (motivo obligatorio), la cadena se detiene y se avisa a quien lo envió.

## Quién ve qué

- **Administrador:** tabla de usuarios → envíos de un usuario → detalle. De un envío ajeno puede ver el avance, reenviar el correo y descargar el documento final, pero no ve el enlace de firma.
- **Usuario:** tabla de sus propios envíos → detalle. Puede crear envíos, sin la firma de la empresa.
- «Empresa» y «usuario» son lo mismo: se agrupa por quien creó el envío.

## API (`/api/docsigner/firma-turnos`, cualquier sesión)

| Método | Ruta | Qué hace |
|---|---|---|
| POST | `/` `{ entidadId, codigo?, emailNotificantes?, certificadoAcronimo?, archivo[], firmantes[{identificacion,nombres,apellidos,email,celular}] }` | Crea todo el envío en una sola operación. El orden de `firmantes` es el orden de firma. `certificadoAcronimo` es solo para administradores. `201 {id}` |
| GET | `/?usuarioId=&pagina=&tamanoPagina=` | Envíos de un usuario (por defecto, el de la sesión; otro, solo el administrador) |
| GET | `/usuarios?pagina=&tamanoPagina=` | Usuarios con el resumen de sus envíos (solo administradores) |
| GET | `/{id}` | Detalle con el estado de cada firmante |
| GET | `/{id}/documentos` | PDF finales en Base64 |
| POST | `/{id}/reenviar` | Reenvía el correo a quien tiene el turno o, si ya firmaron todos, completa el cierre |

Estados del envío: `EnCurso`, `PorCerrar` (firmaron todos pero falló el sello o el cierre), `Completada`, `Rechazada`, `Anulada`, `Vencida`. De cada firmante: `EnEspera`, `EnTurno`, `Firmado`, `Rechazado`.

## Datos

Usa las tablas existentes: una `Solicitud` de tipo Maestra (con los PDF originales) y un `SolicitudDetalle` por firmante. Firmar o rechazar agrega filas hijas (`IdDependiente`); el estado se deduce de ellas (`CadenaTurnos`). El documento final queda en la fila `Solicitud` hija con estado Firmado.

## Sello de la empresa

Si existe la credencial `FIRMARDOCUMENTOQR`, lo hace ese servicio externo (como el sistema anterior). Si no, se firma en DocSigner con el certificado del catálogo.

**Limitación:** la firma local no puede aplicarse a un PDF que ya trae firmas electrónicas (las invalidaría). Con el simulador funciona; si Eclisoft real devuelve PDF firmados electrónicamente, hace falta `FIRMARDOCUMENTOQR`. El envío queda en `PorCerrar` hasta entonces.

## Otras limitaciones

- Entidades que solo admiten `.p12` no permiten turnos, y los firmantes no pueden firmar con su propio certificado.
- No se piden pasaporte, provincia, ciudad ni dirección. Si la cédula ya existe como cliente, se usa el nombre guardado.
- El OTP se comporta como en la firma individual (ver `FIRMA_PUBLICA.md`).
- No hay recordatorios automáticos ni anulación desde la pantalla.

## Verificación

- Pruebas automáticas: `FirmaTurnosApiPruebas` (la firma de cada persona se simula, porque usa un bloqueo propio de SQL Server).
- A mano (2026-12-29), con SQL Server LocalDB y el simulador de Eclisoft: 3 firmantes con 2 PDF y sello, rechazo en el segundo, entidad con OTP, y el recorrido completo en el navegador.
- **No verificado:** Eclisoft real, `FIRMARDOCUMENTOQR` y entrega real de correos.
