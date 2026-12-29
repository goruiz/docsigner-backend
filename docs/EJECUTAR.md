# Cómo ejecutar el backend

## Requisitos
- .NET SDK 10
- SQL Server LocalDB (incluido con Visual Studio). La conexión de desarrollo apunta a `(localdb)\MSSQLLocalDB`.

## Comandos

Desde PowerShell, en la raíz del repositorio del backend:

```powershell
dotnet dev-certs https --trust
dotnet run --project src/DocSigner.Api --launch-profile https
```

`dotnet dev-certs https --trust` solo hace falta la primera vez.

## Qué ocurre al arrancar
- La API queda en `https://localhost:7164` (también `http://localhost:5264`) y Swagger se abre solo.
- En Development crea la base `DocSigner` en LocalDB, aplica las migraciones y siembra datos de prueba: el administrador `admin@docsigner.example` y 12 solicitudes de ejemplo.
- Para detenerla, pulsa `Ctrl+C` en la terminal.

## Inicio de sesión
- En desarrollo: `admin` / `admin` (ver `appsettings.Development.json`). La contraseña se guarda en la base de datos: si la cambia desde el portal, se conserva al reiniciar.
- En otros entornos hay que definir las variables `Jwt__Clave` (mínimo 32 caracteres; sin ella la API no arranca) y, para la primera entrada, `Autenticacion__AdministradorInicial__Email` y `Autenticacion__AdministradorInicial__Contrasena`. Los correos de acceso (clave temporal y recuperación) necesitan `Smtp` configurado y `Portal__UrlBase` (dirección del portal web, para los enlaces).
- En Swagger, usa **Authorize** con el token que devuelve `POST /api/docsigner/auth/login`.

## Si LocalDB no está disponible
La API arranca igual, pero los endpoints que usan la base de datos devuelven error.

## Pruebas

```powershell
dotnet test DocSigner.slnx
```
