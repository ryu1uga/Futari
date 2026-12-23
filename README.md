<p align="center"><img src="src/Futari.Desktop/Assets/futari.png" width="128" alt="Futari" /></p>

# Futari

App de Windows y Android para que dos personas se envíen fotos y videos privados. Cada archivo se cifra en el dispositivo que lo envía, viaja directo al otro por Tailscale y se guarda en una bóveda cifrada atada a su hardware. Solo se puede ver dentro de la app, que bloquea capturas y grabaciones de pantalla.

| De / a | Windows | Android |
|---|---|---|
| **Windows** | Sí | Sí, hasta 100 MB por archivo |
| **Android** | Sí, hasta 100 MB por archivo | Sí, hasta 100 MB por archivo |

Las fotos y los videos se ven en los dos.

Guía completa para instalar y usar: **[GUIA-DE-USO.md](GUIA-DE-USO.md)**.

## Cómo funciona

```
Dispositivo que envía                     Dispositivo que recibe
─────────────────────                     ──────────────────────
foto.jpg ──> cifrado (ECIES P-256)        buzón (puerto 47823)
              │                                 │
              ▼                                 ▼
          cola de salida ──── Tailscale ───> bóveda cifrada
          (si el otro                           │
           está apagado,                        ▼
           espera aquí)                   visor sin capturas
```

- **Entrega directa (predeterminada):** los dispositivos se conectan por Tailscale. Si el otro está apagado, el archivo queda cifrado en la cola de salida y se reintenta cada minuto.
- **Relay (opcional):** en vez de entrega directa, los sobres pueden pasar por un relay en un servidor propio. Ver [Relay](#relay-opcional).

## Estructura

| Ruta | Qué es |
|---|---|
| `src/Futari.Core` | Lógica compartida: cifrado, bóveda, contactos, ajustes, entrega directa, cliente del relay |
| `src/Futari.Desktop` | App de Windows (WPF) |
| `src/Futari.Android` | App de Android (.NET para Android, sin MAUI) |
| `src/Futari.Relay` | Relay opcional (API mínima + Docker) |
| `installer` | Instalador de Windows (Inno Setup) |
| `tests/Futari.Core.Tests` | Pruebas de `Futari.Core` |
| `GUIA-DE-USO.md` | Guía de instalación y uso |

## Desarrollo

### Windows

Requisitos: .NET 10 SDK, Windows 10 2004 o superior.

```bash
dotnet build Futari.sln
dotnet test
dotnet run --project src/Futari.Desktop
```

Para probar dos identidades en la misma PC, la variable `FUTARI_DATA_DIR` cambia la carpeta de datos. Usa un puerto distinto en **Ajustes** para cada una y `127.0.0.1:<puerto>` como dirección:

```powershell
$env:FUTARI_DATA_DIR="$env:TEMP\futari-ella"; dotnet run --project src/Futari.Desktop
```

Para generar el instalador (no necesita .NET en la PC de destino), instala una sola vez Inno Setup:

```bash
winget install --id JRSoftware.InnoSetup.7 -e -s winget
```

Y luego:

```bash
powershell -ExecutionPolicy Bypass -File installer/crear-instalador.ps1
```

Queda en `Releases/Futari-<versión>-instalador.exe`. La versión se cambia en `Directory.Build.props`; súbela en cada entrega. Un instalador nuevo actualiza la versión instalada. Ni actualizar ni desinstalar toca `%LOCALAPPDATA%\Futari`.

### Android

Requisitos: .NET 10 SDK y un celular con Android 9 o superior. `Futari.Android` no está en `Futari.sln`, para que la solución compile sin las herramientas de Android.

Una sola vez, en PowerShell **como administrador**, instala el soporte de Android:

```powershell
dotnet workload install android
```

Y en una terminal normal, el SDK de Android y el JDK, que quedan en `%LOCALAPPDATA%\Android` (el comando acepta sus licencias):

```powershell
dotnet build src/Futari.Android -t:InstallAndroidDependencies -f net10.0-android -p:AcceptAndroidSDKLicenses=True
```

Para generar el APK:

```powershell
dotnet publish src/Futari.Android -c Release -f net10.0-android
```

Queda en `src/Futari.Android/bin/Release/net10.0-android/publish/com.ryu1uga.futari-Signed.apk`.

El APK se firma con la clave de depuración de esta PC (`%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore`). Guarda una copia de ese archivo: un APK firmado con otra clave no se instala encima del anterior, y desinstalar borra la bóveda.

## Seguridad

- **Sobre:** ECIES sobre P-256 con remitente autenticado. La clave AES-256-GCM sale de HKDF-SHA256 sobre dos ECDH: uno con una clave efímera y otro con la clave fija del remitente, lo que prueba quién lo envió. Formato en `src/Futari.Core/Crypto/Envelope.cs`.
- **Borrar para los dos:** quien envía puede pedir que se borre en el otro dispositivo. El pedido es otro sobre cifrado y autenticado, y solo alcanza a lo que envió esa misma persona (`src/Futari.Core/DeleteRequest.cs`).
- **Solo contactos:** la bóveda rechaza sobres de quien no esté en tus contactos.
- **Entrega directa:** protocolo TCP simple (`src/Futari.Core/Direct/DirectProtocol.cs`). Solo se aceptan conexiones desde la red de Tailscale (100.64.0.0/10, fd7a:115c:a1e0::/48) o desde la misma PC. Tailscale agrega su propio cifrado (WireGuard).
- **Clave de la PC:** un secreto maestro aleatorio protegido con una clave RSA del TPM (`Microsoft Platform Crypto Provider`), o con DPAPI si no hay TPM. De él se derivan las claves de la clave privada P-256, el índice, los contactos y los ajustes.
- **Clave del celular:** lo mismo, protegido con una clave AES-256 del Android Keystore, que no se puede exportar.
- **Bóveda:** cada archivo se vuelve a cifrar con una clave propia que solo existe en el índice cifrado. Al borrar, primero se quita esa clave y luego el archivo.
- **Videos:** se reproducen desde la memoria, con LibVLC en Windows y con el reproductor del sistema en Android.
- **Bloqueo en Android:** la app pide la huella o el PIN del celular. Es una barrera de pantalla: la clave no depende de ella, para poder recibir con el celular bloqueado.
- **Visor:** descifra solo en memoria, excluye la ventana de capturas (`WDA_EXCLUDEFROMCAPTURE` en Windows, `FLAG_SECURE` en Android) y se tapa cuando pierde el foco (en Android, también en apps recientes).
- **Datos locales:** `%LOCALAPPDATA%\Futari\` en Windows; en Android, la carpeta privada de la app, excluida de las copias de seguridad. Nunca dentro del repo.
- **Notificaciones de Android:** no dicen quién envió ni qué llegó.

Límite conocido: nada impide fotografiar la pantalla con otro dispositivo.

## Relay (opcional)

Solo si prefieres no usar Tailscale y tienes un servidor:

```bash
cp src/Futari.Relay/docker-compose.example.yml src/Futari.Relay/docker-compose.yml
echo "FUTARI_RELAY_KEY=$(openssl rand -base64 32)" > src/Futari.Relay/.env
docker compose -f src/Futari.Relay/docker-compose.yml up -d --build
```

Ponlo detrás de HTTPS y, en **Ajustes**, elige "Por un relay en un servidor" con su URL y la clave del `.env`. Los sobres se borran al descargarse o a los 7 días.
