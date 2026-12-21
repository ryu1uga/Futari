<p align="center"><img src="src/Futari.Desktop/Assets/futari.png" width="128" alt="Futari" /></p>

# Futari

App de escritorio para que dos personas se envíen fotos y videos privados de PC a PC. Cada archivo se cifra en la PC que lo envía, viaja directo a la otra PC por Tailscale y se guarda en una bóveda cifrada atada a su TPM. Solo se puede ver dentro de la app, que bloquea capturas y grabaciones de pantalla.

Guía completa para instalar y usar: **[GUIA-DE-USO.md](GUIA-DE-USO.md)**.

## Cómo funciona

```
PC de quien envía                         PC de quien recibe
─────────────────                         ──────────────────
foto.jpg ──> cifrado (ECIES P-256)        buzón (puerto 47823)
              │                                 │
              ▼                                 ▼
          cola de salida ──── Tailscale ───> bóveda cifrada (TPM)
          (si la otra PC                        │
           está apagada,                        ▼
           espera aquí)                   visor sin capturas
```

- **Entrega directa (predeterminada):** las PCs se conectan por Tailscale. Si la otra PC está apagada, el archivo queda cifrado en la cola de salida y se reintenta cada minuto.
- **Relay (opcional):** en vez de entrega directa, los sobres pueden pasar por un relay en un servidor propio. Ver [Relay](#relay-opcional).

## Estructura

| Ruta | Qué es |
|---|---|
| `src/Futari.Core` | Lógica compartida: cifrado, bóveda, contactos, ajustes, entrega directa, cliente del relay |
| `src/Futari.Desktop` | App de escritorio WPF |
| `src/Futari.Relay` | Relay opcional (API mínima + Docker) |
| `tests/Futari.Core.Tests` | Pruebas de `Futari.Core` |
| `GUIA-DE-USO.md` | Guía de instalación y uso |

## Desarrollo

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

Para generar una versión que no necesite .NET instalado:

```bash
dotnet publish src/Futari.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

## Seguridad

- **Sobre:** ECIES sobre P-256 con remitente autenticado. La clave AES-256-GCM sale de HKDF-SHA256 sobre dos ECDH: uno con una clave efímera y otro con la clave fija del remitente, lo que prueba quién lo envió. Formato en `src/Futari.Core/Crypto/Envelope.cs`.
- **Solo contactos:** la bóveda rechaza sobres de quien no esté en tus contactos.
- **Entrega directa:** protocolo TCP simple (`src/Futari.Core/Direct/DirectProtocol.cs`). Solo se aceptan conexiones desde la red de Tailscale (100.64.0.0/10, fd7a:115c:a1e0::/48) o desde la misma PC. Tailscale agrega su propio cifrado (WireGuard).
- **Clave de la PC:** un secreto maestro aleatorio protegido con una clave RSA del TPM (`Microsoft Platform Crypto Provider`), o con DPAPI si no hay TPM. De él se derivan las claves de la clave privada P-256, el índice, los contactos y los ajustes.
- **Bóveda:** cada archivo se vuelve a cifrar con una clave propia que solo existe en el índice cifrado. Al borrar, primero se quita esa clave y luego el archivo.
- **Visor:** descifra solo en memoria, excluye la ventana de capturas (`WDA_EXCLUDEFROMCAPTURE`) y se tapa cuando pierde el foco.
- **Datos locales:** `%LOCALAPPDATA%\Futari\`, nunca dentro del repo.

Límite conocido: nada impide fotografiar la pantalla con otro dispositivo.

## Relay (opcional)

Solo si prefieres no usar Tailscale y tienes un servidor:

```bash
cp src/Futari.Relay/docker-compose.example.yml src/Futari.Relay/docker-compose.yml
echo "FUTARI_RELAY_KEY=$(openssl rand -base64 32)" > src/Futari.Relay/.env
docker compose -f src/Futari.Relay/docker-compose.yml up -d --build
```

Ponlo detrás de HTTPS y, en **Ajustes**, elige "Por un relay en un servidor" con su URL y la clave del `.env`. Los sobres se borran al descargarse o a los 7 días.
