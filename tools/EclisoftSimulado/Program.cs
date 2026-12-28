// Simulador MINIMO de ECLISOFT solo para desarrollo local: reproduce el contrato que usa EclisoftClient
// (Features/Firmas/Solicitud/FirmarSolicitud/Infraestructura) para poder recorrer el flujo de firma sin credenciales reales.
// NO valida certificados ni firma criptograficamente: "firmar" estampa el QR en la posición y página pedidas y agrega una marca al final del PDF.
// No sustituye las pruebas contra ECLISOFT real.
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("ECLISOFT_SIMULADO_URL") ?? "http://localhost:5290");
var app = builder.Build();

// Si la API lo lanzó (ver SimuladorEclisoftLocal), se cierra cuando la API termina, incluso si ésta se detiene de golpe.
if (int.TryParse(Environment.GetEnvironmentVariable("ECLISOFT_SIMULADO_PROCESO_PADRE"), out var idPadre))
{
    _ = Task.Run(async () =>
    {
        try
        {
            using var padre = System.Diagnostics.Process.GetProcessById(idPadre);
            await padre.WaitForExitAsync();
        }
        catch (ArgumentException)
        {
            // El proceso padre ya no existe.
        }
        app.Lifetime.StopApplication();
    });
}

var sesiones = new ConcurrentDictionary<long, Sesion>();
var tokens = new ConcurrentDictionary<string, byte>();
long contador = 1000;

// Contrasena que acepta la autenticacion; por defecto la que siembra el seeder de desarrollo.
var usuarioValido = Environment.GetEnvironmentVariable("ECLISOFT_SIMULADO_USUARIO") ?? "simulador";
var contrasenaValida = Environment.GetEnvironmentVariable("ECLISOFT_SIMULADO_CONTRASENA") ?? "simulador";
var otpValido = Environment.GetEnvironmentVariable("ECLISOFT_SIMULADO_OTP") ?? "123456";

IResult Error(int estado, string mensaje) => Results.Json(new { detail = mensaje, status = estado }, statusCode: estado);

bool Autorizado(HttpRequest r) =>
    r.Headers.Authorization.ToString() is { } h && h.StartsWith("Bearer ", StringComparison.Ordinal) && tokens.ContainsKey(h["Bearer ".Length..]);

bool TryObtener(string signuuid, out Sesion sesion)
{
    sesion = null!;
    return long.TryParse(signuuid, out var id) && sesiones.TryGetValue(id, out sesion!);
}

// 1) Autenticacion -> id_token
app.MapPost("/eclisoft/auth", (Credenciales c) =>
{
    if (c.Username != usuarioValido || c.Password != contrasenaValida)
        return Error(401, "Credenciales invalidas.");
    var token = Guid.NewGuid().ToString("N");
    tokens[token] = 0;
    return Results.Json(new { id_token = token, otp = otpValido });
});

// 2) Crear solicitud -> detail = signuuid numerico (multipart con los datos del firmante)
app.MapPost("/eclisoft/solicitud", async (HttpRequest r) =>
{
    if (!Autorizado(r)) return Error(401, "Token invalido.");
    var f = await r.ReadFormAsync();
    foreach (var campo in new[] { "given_name", "serial_number", "email", "mobile_phone_number" })
        if (!f.ContainsKey(campo)) return Error(400, $"Falta el campo '{campo}'.");
    var id = Interlocked.Increment(ref contador);
    sesiones[id] = new Sesion(id, f["serial_number"].ToString());
    return Results.Json(new { detail = id, result = "ok", status = 200 });
});

// 3) Subir documento -> detail[0].id (el cliente concatena el signuuid a la URL)
app.MapPost("/eclisoft/documento/{signuuid}", async (string signuuid, HttpRequest r) =>
{
    if (!Autorizado(r)) return Error(401, "Token invalido.");
    if (!TryObtener(signuuid, out var s)) return Error(404, "Solicitud desconocida.");
    var f = await r.ReadFormAsync();
    var archivo = f.Files["document"];
    if (archivo is null) return Error(400, "Falta el archivo 'document'.");
    using var ms = new MemoryStream();
    await archivo.CopyToAsync(ms);
    var id = Guid.NewGuid().ToString();
    s.Documentos[id] = ms.ToArray();
    return Results.Json(new { detail = new[] { new { id, fileName = archivo.FileName } }, result = "ok", status = 200 });
});

// 4) Subir imagen (QR de la firma)
app.MapPost("/eclisoft/imagen/{signuuid}", async (string signuuid, HttpRequest r) =>
{
    if (!Autorizado(r)) return Error(401, "Token invalido.");
    if (!TryObtener(signuuid, out var s)) return Error(404, "Solicitud desconocida.");
    var f = await r.ReadFormAsync();
    if (f.Files["image"] is null) return Error(400, "Falta el archivo 'image'.");
    using var ms = new MemoryStream();
    await f.Files["image"]!.CopyToAsync(ms);
    s.Imagen = ms.ToArray();
    return Results.Json(new { detail = "imagen recibida", status = 200 });
});

// 5) Generar OTP (en el servicio real envia el codigo al firmante; aqui solo se registra)
app.MapPost("/eclisoft/otp/{signuuid}", (string signuuid, HttpRequest r) =>
{
    if (!Autorizado(r)) return Error(401, "Token invalido.");
    if (!TryObtener(signuuid, out var s)) return Error(404, "Solicitud desconocida.");
    s.OtpGenerado = true;
    return Results.Json(new { detail = "otp generado", status = 200 });
});

// 6) Firmar: exige el orden documento -> imagen -> otp, el OTP correcto y que todos los documentos existan
app.MapPost("/eclisoft/firmar/{signuuid}", async (string signuuid, HttpRequest r) =>
{
    if (!Autorizado(r)) return Error(401, "Token invalido.");
    if (!TryObtener(signuuid, out var s)) return Error(404, "Solicitud desconocida.");
    var cuerpo = await r.ReadFromJsonAsync<FirmaPeticion>();
    if (cuerpo is null || cuerpo.DocumentOptions is not { Count: > 0 }) return Error(400, "Falta documentOptions.");
    if (s.Documentos.Count == 0 || s.Imagen is null || !s.OtpGenerado) return Error(409, "Faltan pasos previos (documento, imagen u otp).");
    if (cuerpo.Otp != otpValido) return Error(403, "OTP invalido.");
    if (cuerpo.DocumentOptions.Any(d => d.Id is null || !s.Documentos.ContainsKey(d.Id))) return Error(404, "Documento desconocido.");
    foreach (var opcion in cuerpo.DocumentOptions)
    {
        try
        {
            s.Documentos[opcion.Id!] = Estampar(s.Documentos[opcion.Id!], s.Imagen, opcion);
        }
        catch (Exception ex)
        {
            return Error(400, $"No se pudo estampar la firma (position '{opcion.Position}', page '{opcion.Page}'): {ex.Message}");
        }
    }
    s.Firmada = true;
    return Results.Json(new { detail = "firmado", status = 200 });
});

// 7) Consultar documento firmado -> bytes del PDF
app.MapGet("/eclisoft/consulta/{signuuid}/signed/{docId}", (string signuuid, string docId, HttpRequest r) =>
{
    if (!Autorizado(r)) return Error(401, "Token invalido.");
    if (!TryObtener(signuuid, out var s)) return Error(404, "Solicitud desconocida.");
    if (!s.Firmada) return Error(409, "La solicitud aun no esta firmada.");
    if (!s.Documentos.TryGetValue(docId, out var pdf)) return Error(404, "Documento desconocido.");
    // Marca de simulacion tras %%EOF (comentario PDF): el archivo sigue abriendose y se distingue del original.
    var marcado = pdf.Concat(Encoding.ASCII.GetBytes($"\n%% FIRMADO CON ECLISOFT SIMULADO - solicitud {s.Id} - {DateTime.UtcNow:O}\n")).ToArray();
    return Results.File(marcado, "application/pdf");
});

app.MapGet("/", () => "Eclisoft simulado (solo desarrollo). Ver docs/PRUEBA_FIRMA_LOCAL.md");

app.Run();

// page: número de página contando desde 1. position: "x1,y1,x2,y2" en puntos, con origen abajo a la izquierda.
static byte[] Estampar(byte[] pdf, byte[] imagen, DocumentoOpcion opcion)
{
    using var documento = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
    var pagina = documento.Pages[int.Parse(opcion.Page!, CultureInfo.InvariantCulture) - 1];
    var c = opcion.Position!.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
    var caja = new XRect(c[0], pagina.Height.Point - c[3], c[2] - c[0], c[3] - c[1]);
    var lado = Math.Min(caja.Width, caja.Height);

    using (var lienzo = XGraphics.FromPdfPage(pagina))
    {
        DibujarQr(lienzo, imagen, caja.X, caja.Y, lado);
    }

    using var salida = new MemoryStream();
    documento.Save(salida, false);
    return salida.ToArray();
}

// El QR de la API (QRCoder) es un PNG en grises de 1 bit, que PDFsharp no sabe cargar como imagen: se dibuja con rectángulos.
// Cualquier otro formato se entrega tal cual a PDFsharp.
static void DibujarQr(XGraphics lienzo, byte[] png, double x, double y, double lado)
{
    // Cabecera IHDR: ancho (byte 16), alto (20), bits por canal (24) y tipo de color (25; 0 = grises).
    if (png.Length < 33 || png[24] != 1 || png[25] != 0)
    {
        using var imagen = XImage.FromStream(new MemoryStream(png));
        lienzo.DrawImage(imagen, x, y, lado, lado);
        return;
    }

    var ancho = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
    var alto = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));

    using var comprimido = new MemoryStream();
    for (var i = 8; i + 8 <= png.Length;)
    {
        var largo = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(i));
        if (Encoding.ASCII.GetString(png, i + 4, 4) == "IDAT")
            comprimido.Write(png, i + 8, largo);
        i += 12 + largo;
    }

    comprimido.Position = 0;
    using var datos = new MemoryStream();
    using (var zlib = new ZLibStream(comprimido, CompressionMode.Decompress))
        zlib.CopyTo(datos);

    var filas = datos.ToArray();
    var bytesPorFila = 1 + (ancho + 7) / 8; // el primer byte de cada fila es el filtro
    if (Enumerable.Range(0, alto).Any(f => filas[f * bytesPorFila] != 0))
        throw new InvalidOperationException("El PNG del QR usa un filtro que el simulador no admite.");

    bool Negro(int fila, int col) => (filas[fila * bytesPorFila + 1 + col / 8] & (0x80 >> (col % 8))) == 0;
    ReadOnlySpan<byte> Fila(int fila) => filas.AsSpan(fila * bytesPorFila, bytesPorFila);

    var escala = lado / ancho;
    lienzo.DrawRectangle(XBrushes.White, x, y, lado, alto * escala);
    for (int fila = 0, siguiente; fila < alto; fila = siguiente)
    {
        // Las filas iguales consecutivas se dibujan de una sola vez.
        for (siguiente = fila + 1; siguiente < alto && Fila(siguiente).SequenceEqual(Fila(fila)); siguiente++) { }

        for (var col = 0; col < ancho; col++)
        {
            if (!Negro(fila, col)) continue;
            var inicio = col;
            while (col + 1 < ancho && Negro(fila, col + 1)) col++;
            lienzo.DrawRectangle(XBrushes.Black, x + inicio * escala, y + fila * escala, (col + 1 - inicio) * escala, (siguiente - fila) * escala);
        }
    }
}

internal sealed record Credenciales(string? Username, string? Password);
internal sealed record DocumentoOpcion(string? Id, string? Position, string? Page);
internal sealed record FirmaPeticion(string? Otp, List<DocumentoOpcion>? DocumentOptions);

internal sealed class Sesion(long id, string identificacion)
{
    public long Id { get; } = id;
    public string Identificacion { get; } = identificacion;
    public ConcurrentDictionary<string, byte[]> Documentos { get; } = new();
    public byte[]? Imagen { get; set; }
    public bool OtpGenerado { get; set; }
    public bool Firmada { get; set; }
}
