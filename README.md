<p align="center"><img src="src/Futari.Desktop/Assets/futari.png" width="128" alt="Futari" /></p>

# Futari

Bóveda local cifrada para fotos y videos privados entre dos personas. Los archivos llegan cifrados de extremo a extremo, se guardan en la PC atados a su TPM y solo se pueden ver dentro de la app, que bloquea capturas y grabaciones de pantalla.

## Estructura

| Ruta | Qué es |
|---|---|
| `src/Futari.Core` | Lógica compartida: bóveda, cifrado, cliente del relay |
| `src/Futari.Desktop` | App de escritorio WPF (bóveda y visor) |
| `src/Futari.Relay` | API mínima que guarda blobs cifrados de forma temporal |
| `tests/Futari.Core.Tests` | Pruebas de `Futari.Core` |
| `mobile/` | App Expo para enviar fotos y videos |

## Requisitos

- .NET 8 SDK
- Windows 10 2004 o superior (para el bloqueo de capturas)
- TPM 2.0 (si no hay, se usa DPAPI como respaldo)
- Node.js para la app móvil

## Compilar

```bash
dotnet build Futari.sln
dotnet run --project src/Futari.Desktop
dotnet run --project src/Futari.Relay
```

## Privacidad

- La bóveda se guarda en `%LOCALAPPDATA%\Futari\`, nunca dentro del repo.
- Ninguna clave privada se guarda en archivos: vive en el TPM del dispositivo.
- El relay solo ve datos cifrados y los borra al confirmarse la descarga.
