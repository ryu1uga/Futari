# Guía de uso de Futari

Futari sirve para que dos personas se envíen fotos y videos privados de PC a PC. Lo que recibes queda guardado cifrado en tu PC y solo se puede ver dentro de la app. Esta guía explica la instalación y el uso, tanto para quien envía como para quien recibe. En Futari las dos personas hacen las dos cosas, así que ambos siguen la guía completa.

## Contenido

1. [Qué necesitas](#1-qué-necesitas)
2. [Instalar Tailscale](#2-instalar-tailscale)
3. [Instalar Futari](#3-instalar-futari)
4. [Configuración inicial](#4-configuración-inicial)
5. [Agregarse como contactos](#5-agregarse-como-contactos)
6. [Enviar fotos y videos](#6-enviar-fotos-y-videos)
7. [Recibir y ver](#7-recibir-y-ver)
8. [Borrar](#8-borrar)
9. [Privacidad: qué hace y qué no hace la app](#9-privacidad-qué-hace-y-qué-no-hace-la-app)
10. [Problemas comunes](#10-problemas-comunes)

---

## 1. Qué necesitas

Cada persona necesita:

- Una PC con **Windows 10 (versión 2004 o superior) o Windows 11**.
- **Tailscale**, gratis para uso personal (paso 2).
- **Futari** (paso 3).
- Ideal, pero no obligatorio: un chip **TPM 2.0**. Casi todas las PCs con Windows 11 lo tienen. Sin TPM la app funciona igual, con una protección algo menor.

Además, una forma de hablar en tiempo real (llamada o videollamada) para confirmar los códigos la primera vez.

## 2. Instalar Tailscale

Tailscale crea una red privada entre sus dos PCs, como si estuvieran en la misma casa aunque estén en países distintos. Futari usa esa red para entregar los archivos de una PC a la otra.

### Quien crea la red (una sola vez)

1. Descarga Tailscale desde <https://tailscale.com/download> e instálalo.
2. Inicia sesión con tu cuenta de Google, Microsoft, Apple o GitHub. Con eso se crea tu red (en Tailscale se llama *tailnet*).
3. Abre el panel de administración (<https://login.tailscale.com/admin>), entra a **Users** y pulsa **Invite users**. Invita a la otra persona por correo.

### La otra persona

1. Acepta la invitación que llegó por correo.
2. Descarga e instala Tailscale desde <https://tailscale.com/download>.
3. Inicia sesión con la cuenta con la que aceptó la invitación.

### Los dos

Comprueben que se ven: en el ícono de Tailscale de la barra de tareas deben aparecer ambas PCs. También pueden abrir una terminal y escribir:

```
tailscale status
```

Anota el **nombre de tu PC** que muestra Tailscale (por ejemplo `pc-ryu`) o su **IP** (empieza con `100.`). Lo necesitas en el paso 4. Para ver solo tu IP:

```
tailscale ip -4
```

## 3. Instalar Futari

### Opción A: con el ejecutable (recomendada para quien no programa)

1. Quien tenga el código genera el ejecutable:
   ```
   dotnet publish src/Futari.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
   ```
2. Comparte la carpeta `publish` (por ejemplo en un .zip). No contiene ningún dato personal.
3. La otra persona descomprime la carpeta donde quiera (por ejemplo `Documentos\Futari`) y abre `Futari.exe`. No necesita instalar .NET.

La primera vez, Windows puede mostrar **"Windows protegió tu PC"** porque la app no está firmada. Pulsa **Más información** y luego **Ejecutar de todas formas**.

### Opción B: desde el código

1. Instala el [.NET 10 SDK](https://dotnet.microsoft.com/download).
2. Clona el repositorio y ejecuta:
   ```
   dotnet run --project src/Futari.Desktop
   ```

### Permitir la conexión en el Firewall de Windows

Al abrir Futari por primera vez, Windows pregunta si permite que la app use la red. Pulsa **Permitir**. La app solo acepta conexiones que vengan por Tailscale, aunque el permiso sea más amplio.

Si quieres limitarlo solo a Tailscale, o si no apareció la pregunta, abre PowerShell **como administrador** y ejecuta:

```powershell
New-NetFirewallRule -DisplayName "Futari (Tailscale)" -Direction Inbound -Protocol TCP -LocalPort 47823 -RemoteAddress 100.64.0.0/10 -Action Allow
```

Si cambias el puerto en Ajustes, usa ese número en lugar de `47823`.

## 4. Configuración inicial

Los dos hacen esto en su propia PC.

1. Abre Futari y pulsa **Ajustes**.
2. Elige **Directo por Tailscale (recomendado)**.
3. En **Tu dirección en Tailscale**, escribe el nombre de tu PC (por ejemplo `pc-ryu`) o tu IP `100.x.y.z`, la que anotaste en el paso 2.
4. Deja el **puerto** en `47823`, salvo que ya lo use otro programa.
5. Pulsa **Guardar**.

En la barra de abajo debe aparecer **"Directo por Tailscale (escuchando en el puerto 47823)"**.

> La bóveda se crea sola la primera vez que abres la app, en `%LOCALAPPDATA%\Futari\`. Esa carpeta solo se puede abrir desde esta PC: si la copias a otra, no sirve.

## 5. Agregarse como contactos

Futari solo acepta archivos de personas que estén en tus contactos. Esto se hace una vez y conviene hacerlo en llamada.

1. Los dos pulsan **Contactos**.
2. Arriba aparece **Tu código de contacto**, que empieza con `futari:` y termina con tu dirección de Tailscale. Pulsa **Copiar** y envíaselo a la otra persona por cualquier chat. El código no es secreto: sirve para que te envíen archivos a ti, no para abrir los tuyos.
3. Cuando recibas el código de la otra persona:
   1. En **Agregar contacto**, escribe su **Nombre**.
   2. Pega su código en **Su código**.
   3. Debajo aparece una **huella** como `84BF-C371-82B0-8E98`.
4. **Confirmen la huella por llamada.** Tú lees la huella que ves en su código y la otra persona la compara con **Tu huella**, que aparece en su ventana de Contactos. Si coinciden, nadie cambió el código en el camino.
5. Pulsa **Agregar**.

Si el código de la otra persona no traía dirección (por ejemplo, porque todavía no la había puesto en Ajustes), elige su nombre en la lista, escribe su dirección de Tailscale y pulsa **Guardar dirección**.

## 6. Enviar fotos y videos

*Para quien envía.*

1. Pulsa **Enviar...**.
2. En **Para**, elige a la persona.
3. Pulsa **Elegir...** y selecciona una o varias fotos o videos. Formatos aceptados: JPG, PNG, GIF, BMP, WEBP, HEIC, MP4 y MOV.
4. Si quieres, escribe un **Mensaje**.
5. Pulsa **Enviar**.

Qué pasa después:

- **Si la otra PC está encendida y con Tailscale conectado**, el archivo llega en segundos y abajo aparece **"Enviado(s) a ..."**.
- **Si la otra PC está apagada**, aparece **"... no está en línea. N archivo(s) en cola; se enviarán solos."** El archivo espera cifrado en tu PC y Futari lo reintenta cada minuto mientras la app esté abierta. Para forzar el intento, pulsa **Sincronizar**.
- **Tus archivos originales no se modifican ni se borran.** Si no quieres conservarlos en tu PC, bórralos tú después de enviarlos.

Para que la cola se vacíe, tu PC y la de la otra persona tienen que estar encendidas, con Tailscale conectado y con Futari abierto al mismo tiempo.

## 7. Recibir y ver

*Para quien recibe.*

- No hay que hacer nada: con Futari abierto, lo que te envían llega solo y abajo aparece **"Recibiste una foto de ..."**.
- Si tu PC estaba apagada, lo pendiente llega cuando la otra persona tenga Futari abierto al mismo tiempo que tú.
- Lo recibido aparece en la lista de la izquierda, del más nuevo al más antiguo, con quién lo envió y su mensaje.
- Haz clic en un elemento para verlo a la derecha.

Por ahora los **videos** se reciben y se guardan, pero todavía no se pueden reproducir dentro de la app. Llegará en una próxima versión.

## 8. Borrar

1. Elige el elemento en la lista.
2. Pulsa **Eliminar** y confirma.

El borrado es definitivo: primero se destruye la clave de ese archivo y luego el archivo. No hay papelera.

Para quitar a una persona: **Contactos**, elige su nombre y **Quitar contacto**. Lo que ya está en tu bóveda se queda, pero ya no podrás enviarle ni recibir nada nuevo de ella, y se descarta lo que tenías en cola para esa persona.

## 9. Privacidad: qué hace y qué no hace la app

**Lo que sí hace:**

- Cifra cada archivo en la PC que lo envía; solo la PC de destino lo puede abrir.
- Rechaza archivos de quien no esté en tus contactos.
- Guarda todo cifrado y atado al TPM de tu PC. Si alguien copia la carpeta de datos a otra PC, no puede abrir nada.
- Bloquea capturas, recortes, grabaciones y compartir pantalla (Discord, OBS, Teams). La ventana sale en negro.
- Tapa el contenido cuando cambias de ventana o la minimizas. Haz clic para volver a verlo.
- No guarda nada en la nube.

**Lo que no puede hacer:**

- Impedir que alguien fotografíe la pantalla con un celular.
- Proteger el archivo original que quien envía tiene en su PC.
- Recuperar algo borrado, ni la bóveda si se daña el disco o se formatea la PC. No hay copias de respaldo, a propósito.

## 10. Problemas comunes

**Lo que envío se queda en cola.**
- Comprueba que las dos PCs tengan Tailscale conectado (`tailscale status`).
- Comprueba que la otra persona tenga Futari abierto.
- En **Contactos**, revisa que su dirección sea la correcta.
- Pídele que revise el Firewall (paso 3).

**"No se pudo abrir el puerto 47823".**
Otro programa usa ese puerto. Cambia el puerto en **Ajustes** y vuelve a copiar tu código de contacto, que ahora incluye el puerto nuevo, para pasárselo a la otra persona. Ella debe actualizar tu dirección en su ventana de Contactos.

**"La otra PC rechazó el archivo: no te tiene en sus contactos".**
La otra persona tiene que agregarte con tu código (paso 5).

**"... rechazó el archivo (¿cambió de PC o de clave?)".**
Si la otra persona reinstaló Windows o cambió de PC, tiene una clave nueva. Quítala de tus contactos y vuelve a agregarla con su código nuevo.

**"Alguien que no está en tus contactos intentó enviarte algo".**
Se rechazó automáticamente. Si era tu pareja, revisa que la hayas agregado con su código actual.

**Una foto no se ve.**
Las fotos HEIC de iPhone necesitan la extensión "HEIF Image Extensions" de la Microsoft Store.

**Windows dice "Windows protegió tu PC".**
Es porque la app no está firmada. Pulsa **Más información** y **Ejecutar de todas formas**.
