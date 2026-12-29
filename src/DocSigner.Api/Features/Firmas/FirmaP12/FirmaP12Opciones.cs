namespace DocSigner.Features.Firmas.FirmaP12;

/// <summary>Sección <c>FirmaP12</c>: qué certificados .p12 se aceptan para firmar.</summary>
public sealed class FirmaP12Opciones
{
    public const string Seccion = "FirmaP12";

    /// <summary>
    /// Exige que el certificado lo haya emitido una de las entidades de <see cref="RutaCertificadosConfiables"/>.
    /// Solo en desarrollo debe ser <c>false</c>: sin esta comprobación cualquiera puede fabricarse un certificado con la cédula de otra persona.
    /// </summary>
    public bool ExigirCadenaConfiable { get; set; } = true;

    /// <summary>Consulta (CRL/OCSP) que el certificado no esté revocado. Requiere salida a internet.</summary>
    public bool ComprobarRevocacion { get; set; } = true;

    /// <summary>
    /// Carpeta con los certificados raíz e intermedios (<c>.cer</c>, <c>.crt</c>, <c>.pem</c>) de las entidades certificadoras aceptadas.
    /// Si es relativa, parte de la carpeta de la API.
    /// </summary>
    public string RutaCertificadosConfiables { get; set; } = "certificados-confiables";
}
