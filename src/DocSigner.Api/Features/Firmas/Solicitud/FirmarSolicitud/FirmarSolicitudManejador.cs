using FluentValidation;
using Microsoft.EntityFrameworkCore;
using DocSigner.Features.Firmas.CatalogoCredenciales;
using DocSigner.Features.Firmas.Solicitud.Documento;
using DocSigner.Features.Firmas.Solicitud.FirmarSolicitud.Infraestructura;
using DocSigner.Infrastructure.AlmacenDocumentos;
using DocSigner.Infrastructure.Persistence;
using DocSigner.Core.Excepciones;
using DocSigner.Core.Utilitarios;
using EntidadFirmaEntidad = DocSigner.Features.Firmas.Entidad.EntidadFirmaEntidad;

namespace DocSigner.Features.Firmas.Solicitud.FirmarSolicitud;

/// <summary>
/// Busca la solicitud vigente para el Guid/Identificacion/Entidad recibidos y, si ya esta firmada, retorna la solicitud
/// existente (idempotencia); en caso contrario invoca el pipeline sincrono ECLISOFT, persiste la nueva
/// <see cref="SolicitudEntidad"/> y sus <see cref="DocumentoEntidad"/>, intenta la subida best-effort al Gestor Documental
/// y despacha las notificaciones/redirecciones CRM.
/// </summary>
public class FirmarSolicitudManejador(
    IFabricaContextoBaseDatos fabricaContexto,
    IValidator<FirmarSolicitudSolicitudDto> validador,
    IEclisoftClient eclisoftClient,
    ICatalogoCredencialesQueryService catalogoCredencialesQueryService,
    RegistrarSolicitudFirmadaManejador registrar,
    ILogger<FirmarSolicitudManejador> logger,
    IAlmacenDocumentos almacenDocumentos)
{
    private const string IdentificadorAutenticacion = "ECLISOFTAUTENTICACION";
    private const string IdentificadorAutenticacionOtp = "ECLISOFTAUTENTICACIONOTP";
    private const string IdentificadorCrearSolicitud = "ECLISOFTCREARSOLICITUD";
    private const string IdentificadorSubirDocumento = "ECLISOFTSUBIRDOCUMENTO";
    private const string IdentificadorSubirImagen = "ECLISOFTSUBIRIMAGEN";
    private const string IdentificadorGenerarOtp = "ECLISOFTGENERAROTP";
    private const string IdentificadorFirmarDocumento = "ECLISOFTFIRMARDOCUMENTO";
    private const string IdentificadorConsultarDocumentoFirmado = "ECLISOFTCONSULTARDOCUMENTOFIRMADO";

    public async Task<FirmarSolicitudRespuestaDto> EjecutarAsync(FirmarSolicitudSolicitudDto solicitud, CancellationToken cancellationToken = default)
    {
        try
        {
            return await EjecutarConTrazaAsync(solicitud, cancellationToken);
        }
        catch (Exception excepcion)
        {
            var motivo = excepcion is EclisoftNoDisponibleException noDisponible ? noDisponible.Detalle : excepcion.Message;
            TrazaFirma.Titulo("LA FIRMA FALLO (no se guardó nada como firmado)", $"{excepcion.GetType().Name}: {motivo}");
            logger.LogWarning(excepcion, "La firma de la solicitud {Guid} falló ({Tipo}): {Motivo}", solicitud.Guid, excepcion.GetType().Name, motivo);
            throw;
        }
    }

    private async Task<FirmarSolicitudRespuestaDto> EjecutarConTrazaAsync(FirmarSolicitudSolicitudDto solicitud, CancellationToken cancellationToken)
    {
        var resultadoValidacion = await validador.ValidateAsync(solicitud, cancellationToken);
        if (!resultadoValidacion.IsValid)
            throw new ValidacionAppException(resultadoValidacion.Errors);

        await using var control = await ControlIntentoFirma.AdquirirAsync(fabricaContexto, "Solicitud", solicitud.Guid, cancellationToken);
        await using var dbContext = await fabricaContexto.CrearDbContextDocSignerAsync();

        var entidad = await dbContext.EntidadesFirma
            .FirstOrDefaultAsync(e => e.Id == solicitud.Entidad, cancellationToken)
            ?? throw new ReglaNegocioException("No se encontro la entidad de firma especificada.");

        TrazaFirma.Titulo($"INICIO DE FIRMA  (solicitud {solicitud.Guid})",
            $"Firmante : {solicitud.Identificacion} | {solicitud.Email}",
            $"Entidad  : {entidad.Descripcion} (código {entidad.Codigo}) | exige OTP: {(entidad.Otp == 1 ? "sí" : "no")} | posición de firma: {entidad.PosicionFirma ?? "10, 10, 150, 59 (por defecto)"}",
            $"OTP digitado por el cliente: {(string.IsNullOrEmpty(solicitud.OTP) ? "(ninguno)" : solicitud.OTP)}");

        var solicitudFirmada = await dbContext.Solicitudes
            .Where(s => s.IdDependiente == solicitud.Guid
                && s.Identificacion == solicitud.Identificacion
                && s.EntidadId == entidad.Id
                && s.Estado != null && s.Estado.Codigo == CodigosCatalogo.Estados.Firmado)
            .OrderByDescending(s => s.FechaIngreso)
            .ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var intentoExistente = await ControlIntentoFirma.VerificarAsync(dbContext, "Solicitud", solicitud.Guid, solicitudFirmada?.Id, cancellationToken);

        if (solicitudFirmada is not null)
        {
            if (string.IsNullOrWhiteSpace(solicitudFirmada.SignUuid))
                throw new ReglaNegocioException("La solicitud firmada no tiene SignUuid; requiere revision manual.");

            var documentosFirmados = await dbContext.Documentos
                .Where(d => d.SolicitudId == solicitudFirmada.Id)
                .ToListAsync(cancellationToken);
            ControlIntentoFirma.VerificarResultado(intentoExistente, solicitudFirmada.SignUuid, solicitudFirmada.DocId, documentosFirmados.Count);
            await DocumentosFirmaUtilitario.LeerDocumentosAsync(documentosFirmados, almacenDocumentos, cancellationToken);
            await registrar.NotificarObservadoresAsync(new(solicitud.Guid, solicitudFirmada.Id, entidad.Id, EsReintento: true));

            TrazaFirma.Titulo("YA ESTABA FIRMADA: no se llama a Eclisoft",
                $"Se devuelve la firma guardada: solicitud {solicitudFirmada.Id} (signuuid {solicitudFirmada.SignUuid})");
            return MapearRespuesta(solicitudFirmada);
        }

        if (entidad.MetodoFirma == Entidad.MetodoFirma.CertificadoP12)
            throw new ReglaNegocioException("Esta solicitud solo admite la firma con certificado .p12.");

        var solicitudEntidad = await dbContext.Solicitudes
            .Where(s => s.IdDependiente == solicitud.Guid
                && s.Identificacion == solicitud.Identificacion
                && s.EntidadId == entidad.Id
                && FechaEcuador.Ahora <= s.FechaVigencia)
            .OrderByDescending(s => s.FechaVigencia)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Solicitud", solicitud.Guid);

        var cliente = await dbContext.Clientes
            .FirstOrDefaultAsync(c => c.Identificacion == solicitud.Identificacion, cancellationToken);

        // ETAPA 0: Pipeline sincrono ECLISOFT (autenticar, crear solicitud, subir documentos, firmar y consultar).
        var (archivosFirmados, signUuidFirma, docIdFirma, intento) = await FirmarEnEclisoftAsync(dbContext, solicitudEntidad, entidad, solicitud, cancellationToken);
        TrazaFirma.Titulo("ECLISOFT TERMINO LAS 7 LLAMADAS", $"signuuid = {signUuidFirma} | PDF firmados recibidos: {archivosFirmados.Count}");

        var nuevaSolicitud = await registrar.EjecutarAsync(dbContext, entidad, solicitudEntidad, solicitud, cliente,
            new ResultadoFirma(archivosFirmados, signUuidFirma, docIdFirma), intento, cancellationToken);

        TrazaFirma.Titulo("FIRMA COMPLETADA", $"Solicitud firmada: {nuevaSolicitud.Id} | signuuid {nuevaSolicitud.SignUuid}");
        return MapearRespuesta(nuevaSolicitud);
    }

    /// <summary>
    /// Orquesta el pipeline sincrono contra ECLISOFT (autenticar, crear solicitud, subir
    /// documento(s), subir imagen QR, generar OTP, firmar y consultar documento(s) firmado(s)). Cualquier fallo en un
    /// paso intermedio detiene el flujo y lanza <see cref="ReglaNegocioException"/>.
    /// </summary>
    private async Task<(List<byte[]> Archivos, string SignUuid, string DocId, IntentoFirmaEntidad Intento)> FirmarEnEclisoftAsync(
        DocSigner.Infrastructure.Persistence.BddDocSignerContext dbContext,
        SolicitudEntidad solicitudEntidad,
        EntidadFirmaEntidad entidad,
        FirmarSolicitudSolicitudDto solicitud,
        CancellationToken cancellationToken)
    {
        var documentos = await dbContext.Documentos
            .Where(d => d.SolicitudId == solicitudEntidad.Id)
            .ToListAsync(cancellationToken);
        var contenidos = await DocumentosFirmaUtilitario.LeerDocumentosAsync(documentos, almacenDocumentos, cancellationToken);
        // Se calcula antes de crear nada en Eclisoft: un PDF ilegible no debe dejar una solicitud a medias.
        var ultimasPaginas = DocumentosFirmaUtilitario.ObtenerUltimasPaginas(contenidos);
        TrazaFirma.Nota($"DocSigner leyó {documentos.Count} PDF original(es) del almacén: {string.Join(", ", documentos.Select(d => $"'{d.Nombre}' ({TrazaFirma.Tamano(contenidos[d.Id].Length)})"))}");
        TrazaFirma.Nota("Las URLs de cada paso salen de la tabla CatalogoCredencial (identificadores ECLISOFT...). Ahora las 7 llamadas a Eclisoft:");

        var cliente = await dbContext.Clientes
            .FirstOrDefaultAsync(c => c.Identificacion == solicitud.Identificacion, cancellationToken);

        // Validación previa: revisa de una vez TODAS las credenciales de esta firma (existencia, URL, usuario/contraseña, OTP) para
        // no descubrir un problema de configuración a mitad del proceso, con la solicitud ya creada en Eclisoft.
        var identificadorAutenticacion = solicitud.VerificacionOTP == 1 ? IdentificadorAutenticacionOtp : IdentificadorAutenticacion;
        var requeridas = ReglasEclisoft.ParaFirma(solicitud.VerificacionOTP == 1).ToList();
        var credenciales = new Dictionary<string, CatalogoCredencialEntidad?>();
        foreach (var requerida in requeridas)
            credenciales[requerida.Identificador] = await catalogoCredencialesQueryService.BuscarPorIdentificadorAsync(requerida.Identificador, cancellationToken);

        var hallazgos = ReglasEclisoft.Validar(requeridas, credenciales);
        foreach (var advertencia in hallazgos.Where(h => !h.EsError))
        {
            TrazaFirma.Nota($"ATENCION [{advertencia.Identificador}] {advertencia.Mensaje}");
            logger.LogWarning("Credencial {Identificador}: {Mensaje}", advertencia.Identificador, advertencia.Mensaje);
        }

        var erroresConfiguracion = hallazgos.Where(h => h.EsError).ToList();
        if (erroresConfiguracion.Count > 0)
        {
            foreach (var error in erroresConfiguracion)
                TrazaFirma.Nota($"CONFIGURACION INCORRECTA [{error.Identificador}] {error.Mensaje}");
            throw new ReglaNegocioException("La configuración de ECLISOFT está incompleta o es incorrecta: "
                + string.Join(" | ", erroresConfiguracion.Select(e => $"[{e.Identificador}] {e.Mensaje}")));
        }

        var credencialAutenticacion = credenciales[identificadorAutenticacion]!;

        // El OTP que se envía al firmar: el de la credencial y, si está vacío, el que digitó el cliente (el real, que Eclisoft le envía en el paso 5).
        var otpFirma = ReglasEclisoft.ElegirOtp(credencialAutenticacion.Otp, solicitud.OTP)
            ?? throw new ReglaNegocioException($"No hay OTP para firmar: la columna Otp de la credencial '{identificadorAutenticacion}' está vacía y el cliente no digitó ningún código.");

        var autenticacion = await eclisoftClient.AutenticarAsync(
            credencialAutenticacion.Url ?? string.Empty,
            credencialAutenticacion.Usuario ?? string.Empty,
            credencialAutenticacion.Contrasena ?? string.Empty,
            cancellationToken);

        if (!autenticacion.Exitoso || string.IsNullOrEmpty(autenticacion.Datos?.IdToken))
            throw new ReglaNegocioException($"Fallo la autenticacion en ECLISOFT: {autenticacion.Mensaje}");

        autenticacion.Datos.Otp = otpFirma;
        TrazaFirma.Nota($"OTP que se usará para firmar = {otpFirma} ({(string.IsNullOrWhiteSpace(credencialAutenticacion.Otp) ? "el que digitó el cliente: la columna Otp de la credencial está vacía" : $"columna Otp de la credencial '{identificadorAutenticacion}'")})");
        var token = autenticacion.Datos.IdToken;

        var credencialCrearSolicitud = credenciales[IdentificadorCrearSolicitud]!;

        var clienteEclisoft = new EclisoftClienteDto
        {
            Nombres = cliente?.Nombres,
            Identificacion = solicitud.Identificacion,
            Email = solicitud.Email,
            Celular = solicitud.Celular,
            Provincia = cliente?.Provincia,
            Ciudad = cliente?.Ciudad,
            Direccion = cliente?.Direccion,
            ApellidoPaterno = cliente?.ApellidoPaterno,
            ApellidoMaterno = cliente?.ApellidoMaterno
        };

        if (cliente is null || ReglasEclisoft.EsRelleno(cliente.Nombres) || ReglasEclisoft.EsRelleno(cliente.ApellidoPaterno))
        {
            const string aviso = "Los nombres/apellidos del firmante están vacíos o son de relleno ('...'): Eclisoft puede rechazar la creación de la solicitud. "
                + "Cargue la credencial MICROSERVICIOSCONSULTARCLIENTE o envíe 'cliente' al crear la solicitud.";
            TrazaFirma.Nota($"ATENCION {aviso}");
            logger.LogWarning("Solicitud {Guid}: {Aviso}", solicitud.Guid, aviso);
        }

        var intento = await ControlIntentoFirma.IniciarAsync(dbContext, "Solicitud", solicitud.Guid, entidad.Id, solicitud.Identificacion, cancellationToken);
        var crearSolicitud = await eclisoftClient.CrearSolicitudAsync(credencialCrearSolicitud.Url ?? string.Empty, token, clienteEclisoft, cancellationToken);
        if (!crearSolicitud.Exitoso || !crearSolicitud.Datos.HasValue || crearSolicitud.Datos.Value <= 0)
            throw new ReglaNegocioException($"No se obtuvo un identificador valido de ECLISOFT; requiere conciliacion manual. {crearSolicitud.Mensaje}");

        var signUuid = crearSolicitud.Datos.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        intento.SignUuid = signUuid;
        await dbContext.SaveChangesAsync(cancellationToken);

        var credencialSubirDocumento = credenciales[IdentificadorSubirDocumento]!;

        // El id usado luego para firmar (FDocumentos.id)
        // es el id devuelto por ECLISOFT en la subida (doc.detail[0].id), no el id local de la BD.
        var idsDocumentosEclisoft = new Dictionary<Guid, string>();

        foreach (var documento in documentos)
        {
            var subidaDocumento = await eclisoftClient.SubirDocumentoAsync(
                credencialSubirDocumento.Url ?? string.Empty,
                signUuid,
                token,
                ReglasEclisoft.NombreArchivo(documento.Nombre, documento.Extension),
                contenidos[documento.Id],
                cancellationToken);

            if (!subidaDocumento.Exitoso)
                throw new ReglaNegocioException($"Fallo la subida del documento '{documento.Nombre}' en ECLISOFT: {subidaDocumento.Mensaje}");

            if (string.IsNullOrWhiteSpace(subidaDocumento.Datos))
                throw new ReglaNegocioException($"ECLISOFT no retorno un id valido para el documento '{documento.Nombre}' subido.");

            idsDocumentosEclisoft[documento.Id] = subidaDocumento.Datos;
        }

        if (idsDocumentosEclisoft.Values.Distinct(StringComparer.Ordinal).Count() != documentos.Count)
            throw new ReglaNegocioException("ECLISOFT devolvio identificadores de documentos repetidos; requiere conciliacion manual.");

        var credencialSubirImagen = credenciales[IdentificadorSubirImagen]!;
        // El QR codifica un texto compuesto con los
        // datos del firmante, no solo el signUuid.
        var nombreFirmante = !string.IsNullOrWhiteSpace(solicitud.Nombre)
            ? solicitud.Nombre
            : cliente?.Nombres ?? string.Empty;

        var textoQr = $"Identificación: {solicitud.Identificacion}\n" +
            $"Nombre: {nombreFirmante}\n" +
            $"Correo Electrónico: {solicitud.Email}\n" +
            $"Fecha Firma: {FechaEcuador.Ahora:yyyy-MM-dd}";

        var qrBytes = GenerarQrUtilitario.Generar(textoQr);
        var subidaImagen = await eclisoftClient.SubirImagenAsync(credencialSubirImagen.Url ?? string.Empty, signUuid, token, qrBytes, "qr.png", cancellationToken);
        if (!subidaImagen.Exitoso)
            throw new ReglaNegocioException($"Fallo la subida de la imagen QR en ECLISOFT: {subidaImagen.Mensaje}");

        var credencialGenerarOtp = credenciales[IdentificadorGenerarOtp]!;

        var generarOtp = await eclisoftClient.GenerarOtpAsync(credencialGenerarOtp.Url ?? string.Empty, signUuid, token, cancellationToken);
        if (!generarOtp.Exitoso)
            throw new ReglaNegocioException($"Fallo la generacion del OTP en ECLISOFT: {generarOtp.Mensaje}");

        var otp = autenticacion.Datos.Otp;

        var credencialFirmarDocumento = credenciales[IdentificadorFirmarDocumento]!;

        // La posicion de firma siempre se toma de la configuracion de la Entidad, no del request.
        var posicionFirma = entidad.PosicionFirma;

        // La firma siempre se estampa en la última página de cada documento.
        var posiciones = documentos
            .Where(documento => idsDocumentosEclisoft.ContainsKey(documento.Id))
            .Select(documento => new EclisoftDocumentoFirmaDto
            {
                Id = idsDocumentosEclisoft[documento.Id],
                Posicion = posicionFirma ?? "10, 10, 150, 59",
                Pagina = ultimasPaginas[documento.Id]
            })
            .ToList();

        var firmarDocumento = await eclisoftClient.FirmarDocumentoAsync(credencialFirmarDocumento.Url ?? string.Empty, signUuid, token, otp, posiciones, cancellationToken);
        if (!firmarDocumento.Exitoso)
            throw new ReglaNegocioException($"Fallo la firma del documento en ECLISOFT: {firmarDocumento.Mensaje}");

        var credencialConsultarDocumentoFirmado = credenciales[IdentificadorConsultarDocumentoFirmado]!;

        var idsDocumentos = documentos
            .Where(documento => idsDocumentosEclisoft.ContainsKey(documento.Id))
            .Select(documento => idsDocumentosEclisoft[documento.Id])
            .ToList();
        var documentosFirmadosBase64 = await eclisoftClient.ConsultarDocumentoFirmadoAsync(credencialConsultarDocumentoFirmado.Url ?? string.Empty, signUuid, token, idsDocumentos, cancellationToken);

        var archivosFirmados = documentosFirmadosBase64
            .Select(Convert.FromBase64String)
            .ToList();
        if (archivosFirmados.Count != documentos.Count || archivosFirmados.Any(archivo => archivo.Length == 0))
            throw new ReglaNegocioException("ECLISOFT no devolvio todos los documentos firmados con contenido; requiere conciliacion manual.");

        // SignUuid es el signuuid de ECLISOFT de ESTA firma (no el de
        // la solicitud anterior) y DocId es la lista serializada de ids de documentos de ECLISOFT.
        var docId = System.Text.Json.JsonSerializer.Serialize(idsDocumentos);

        return (archivosFirmados, signUuid, docId, intento);
    }

    private static FirmarSolicitudRespuestaDto MapearRespuesta(SolicitudEntidad solicitud) => new()
    {
        Id = solicitud.Id,
        EstadoId = solicitud.EstadoId,
        EntidadId = solicitud.EntidadId,
        SubEntidadId = solicitud.SubEntidadId,
        Codigo = solicitud.Codigo,
        IdDependiente = solicitud.IdDependiente,
        Identificacion = solicitud.Identificacion,
        Email = solicitud.Email,
        Celular = solicitud.Celular,
        FechaIngreso = solicitud.FechaIngreso,
        FechaVigencia = solicitud.FechaVigencia,
        IngresoGestorDocumental = solicitud.IngresoGestorDocumental,
        DescripcionIngresoGestorDocumental = solicitud.DescripcionIngresoGestorDocumental,
        SignUuid = solicitud.SignUuid,
        DocId = solicitud.DocId,
        UrlFirma = solicitud.UrlFirma,
        MotivoRechazo = solicitud.MotivoRechazo,
        SolicitudValida = solicitud.SolicitudValida
    };
}
