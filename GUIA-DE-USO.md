# Guía de uso de Futari

Futari sirve para que dos personas se envíen fotos y videos privados entre computadoras con Windows y celulares con Android. Lo que recibes queda guardado cifrado en tu dispositivo y solo se puede ver dentro de la app. Las dos personas siguen la guía completa, porque ambas envían y reciben.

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

En cada dispositivo:

- **Windows 10 (versión 2004 o superior) o Windows 11**, o **Android 9 o superior**.
- **Tailscale**, gratis para uso personal (paso 2).
- **Futari** (paso 3).

Funciona en cualquier combinación:

| De / a | Windows | Android |
|---|---|---|
| **Windows** | Sí | Sí, hasta 100 MB por archivo |
| **Android** | Sí, hasta 100 MB por archivo | Sí, hasta 100 MB por archivo |

También necesitan hablar en tiempo real (una llamada) para confirmar los códigos la primera vez.

**Si usas PC y celular,** cada uno es un dispositivo aparte, con su propia bóveda y su propio código. Lo que llega al celular no aparece en la PC. La otra persona debe agregar los dos como contactos, por ejemplo "Ryu PC" y "Ryu celular".

## 2. Instalar Tailscale

Tailscale crea una red privada entre sus dispositivos, como si estuvieran en la misma casa aunque estén en países distintos.

### Quien crea la red (una sola vez)

1. Instala Tailscale: en Windows, desde <https://tailscale.com/download>; en Android, desde Google Play.
2. Inicia sesión con tu cuenta de Google, Microsoft, Apple o GitHub. Con eso se crea tu red.
3. Abre el panel de administración (<https://login.tailscale.com/admin>), entra a **Users** e invita a la otra persona.

### La otra persona

1. Acepta la invitación.
2. Instala Tailscale e inicia sesión con la cuenta con la que aceptó.

### En cada celular

1. Al abrir Tailscale, acepta el permiso para crear una conexión VPN y activa la conexión.
2. Para que no se desconecte, abre los ajustes de Android, busca **VPN**, entra a los ajustes de Tailscale y activa **VPN siempre activa**. No actives "Bloquear conexiones sin VPN".

Android solo permite una VPN a la vez: si usas otra, Tailscale se desconecta y Futari no puede enviar ni recibir.

### Comprobar

En la app de Tailscale de cada dispositivo deben aparecer los demás. Cada uno tiene una **IP que empieza con `100.`**.

## 3. Instalar Futari

### En Windows

1. Quien tenga el código genera el ejecutable:
   ```
   dotnet publish src/Futari.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
   ```
2. Comparte la carpeta `publish` **completa** (por ejemplo en un .zip): dentro va `libvlc`, que hace falta para los videos. No contiene ningún dato personal.
3. La otra persona la descomprime donde quiera y abre `Futari.exe`. No necesita instalar .NET.
4. Si Windows muestra **"Windows protegió tu PC"**, pulsa **Más información** y luego **Ejecutar de todas formas**. Aparece porque la app no está firmada.
5. Cuando el Firewall pregunte, pulsa **Permitir**.

Si no apareció la pregunta del Firewall, abre PowerShell **como administrador** y ejecuta:

```powershell
New-NetFirewallRule -DisplayName "Futari (Tailscale)" -Direction Inbound -Protocol TCP -LocalPort 47823 -RemoteAddress 100.64.0.0/10 -Action Allow
```

### En Android

1. Quien tenga el código genera el APK. Los pasos están en el [README](README.md#android).
2. Pasa el archivo `com.ryu1uga.futari-Signed.apk` al celular, por cable o por Drive.
3. Ábrelo desde el celular. Android pedirá permiso para **instalar apps desconocidas** desde esa app: actívalo y vuelve atrás. Después de instalar puedes quitar ese permiso.
4. Si Play Protect avisa que no conoce la app, elige instalar de todas formas.
5. Al abrir Futari, acepta las **notificaciones**.

Para actualizar, instala el APK nuevo encima. **No desinstales la app: eso borra la bóveda para siempre.**

## 4. Configuración inicial

En cada dispositivo:

1. Conecta Tailscale.
2. Abre Futari y entra a **Ajustes**.
3. Deja elegido **Directo por Tailscale (recomendado)**.
4. En **Tu dirección en Tailscale**, pulsa **Detectar**. Compara la IP con la que muestra la app de Tailscale: deben ser iguales.
5. Deja el **puerto** en `47823`.
6. Pulsa **Guardar**.

**Solo en Android,** antes de guardar:

- Deja marcado **Pedir huella o PIN para abrir Futari**. Usa el desbloqueo del celular, así que el celular debe tener uno.
- Deja marcado **Recibir aunque la app esté cerrada**. Verás una notificación fija que dice "Listo para recibir".
- Pulsa **Quitar restricción de batería** y acepta. Sin esto, Android corta la red de Futari cuando el celular lleva un rato quieto.

La pantalla principal debe decir **"escuchando en el puerto 47823"**.

## 5. Agregarse como contactos

Futari solo acepta archivos de tus contactos. Se hace una vez y conviene hacerlo en llamada.

1. Los dos entran a **Contactos**.
2. Pulsa **Copiar** (o **Compartir** en Android) y envíale **tu código** a la otra persona por cualquier chat. Empieza con `futari:` y termina con tu dirección. No es secreto: sirve para enviarte archivos, no para abrir los tuyos.
3. Cuando recibas el suyo, escribe su **nombre** y pega su **código**. Debajo aparece una **huella** como `84BF-C371-82B0-8E98`.
4. **Confirmen la huella por llamada.** Debe ser igual a **Tu huella**, que la otra persona ve en su propia pantalla de Contactos.
5. Pulsa **Agregar**.

Para cambiar la dirección de un contacto: en Windows, elígelo en la lista y usa **Guardar dirección**; en Android, tócalo.

## 6. Enviar fotos y videos

1. Pulsa **Enviar**.
2. Elige a la persona.
3. Pulsa **Elegir** y selecciona uno o varios archivos.
4. Si quieres, escribe un **mensaje**.
5. Si quieres que llegue tapado, marca **Marcar como spoiler**. El otro lo ve solo al presionarlo, y se vuelve a tapar cuando sale. El mensaje no se tapa.
6. Pulsa **Enviar**.

Qué pasa después:

- **Si el otro dispositivo está conectado,** llega en el momento y ves "Enviado".
- **Si no,** queda cifrado en cola en tu dispositivo. Futari lo reintenta cada minuto. Para intentarlo ya, pulsa **Sincronizar**.
- **Tus originales no se modifican ni se borran.** Siguen en tu galería o carpeta, y en la copia de Google Fotos si la usas.

Para que la cola se entregue, los dos dispositivos deben coincidir encendidos, con Tailscale conectado y con Futari en marcha: abierto en Windows; abierto o con la notificación fija en Android.

En Android, espera en la pantalla de envío hasta que termine de cifrar.

## 7. Recibir y ver

No hay que hacer nada: lo que te envían llega solo.

- **Windows:** con Futari abierto, el aviso aparece abajo.
- **Android:** si la app está cerrada, llega la notificación **"Tienes algo nuevo"**, que no dice de quién ni qué es.

Toca o haz clic en un elemento de la lista para verlo. Para los videos:

- **Windows:** usa el botón **Pausar**, la barra para moverte y la de **Volumen**. El video se pausa y se oculta al cambiar de ventana.
- **Android:** toca la imagen para pausar o seguir, y arrastra la barra para moverte. El volumen se cambia con los botones del celular.

### Recibidos y Enviados

La lista tiene dos pestañas. En **Enviados** ves una copia de lo que mandaste, con su estado:

- **en cola:** todavía no llegó.
- **entregado:** el otro dispositivo confirmó que lo guardó. No significa que ya lo hayan visto.
- **rechazado:** el otro dispositivo no lo aceptó.

Las copias se guardan cifradas en tu dispositivo y ocupan espacio. Lo que enviaste con versiones anteriores no aparece.

## 8. Borrar

Abre o elige el elemento y pulsa **Eliminar**. Es definitivo: no hay papelera.

### Si te arrepientes de algo que enviaste

En **Enviados**, elige el elemento, pulsa **Eliminar** y luego:

- **Para los dos** (en Windows, **Sí**): se borra también en el otro dispositivo.
- **Solo mi copia** (en Windows, **No**): la otra persona lo conserva, y ya no podrás borrárselo desde aquí.

Si el otro dispositivo está desconectado, queda como **"se borrará cuando se conecte"** y hasta entonces todavía se puede ver allá. Tu copia desaparece cuando el otro confirma. A la otra persona le aparece un aviso de que borraste algo, sin decir qué.

Los dos necesitan una versión de Futari con esta función. Borrarlo no evita que ya lo hayan visto o fotografiado con otro celular.

Para quitar a una persona, entra a **Contactos**, elígela y pulsa **Quitar contacto**. Lo que ya está en tu bóveda se queda, y se descarta lo que tenías en cola para ella.

## 9. Privacidad: qué hace y qué no hace la app

**Lo que sí hace:**

- Cifra cada archivo en el dispositivo que lo envía; solo el de destino lo puede abrir.
- Rechaza archivos de quien no esté en tus contactos.
- Guarda todo cifrado y atado a tu dispositivo. Copiar los datos a otro no sirve.
- Bloquea capturas, grabaciones y compartir pantalla.
- Oculta el contenido al cambiar de ventana en Windows y en "apps recientes" en Android.
- No guarda nada en la nube.

**Lo que no puede hacer:**

- Impedir que alguien fotografíe la pantalla con otro celular.
- Proteger el archivo original de quien envía.
- Protegerte de quien conozca el PIN de tu celular, o de quien use tu PC con tu sesión abierta: en Windows, Futari no pide contraseña.
- Recuperar algo borrado, ni la bóveda si formateas, pierdes el dispositivo o desinstalas la app en Android. No hay copias de respaldo, a propósito.

## 10. Problemas comunes

**Lo que envío se queda en cola.**
- Comprueba que los dos tengan Tailscale conectado y que se vean entre sí.
- Comprueba que el otro tenga Futari en marcha.
- En **Contactos**, revisa que su dirección sea la que muestra su Tailscale.
- Si el otro usa Windows, que revise el Firewall (paso 3).
- Si el otro usa Android, que abra la app un momento y revise la restricción de batería (paso 4).

**Todo figura conectado en Tailscale, pero nada llega.**
En la PC, abre PowerShell y prueba con la IP del otro dispositivo:

```powershell
tailscale ping --tsmp --c 3 100.x.y.z
```

Si no sale `pong`, el problema es de Tailscale y no de Futari. Nos pasó con la versión 1.106 en los dos dispositivos. Prueba en este orden:

1. Reinicia el celular y, en PowerShell **como administrador**, ejecuta `Restart-Service Tailscale`.
2. Si sigue igual, baja Tailscale en la PC a la versión anterior y repite la prueba:
   ```powershell
   tailscale set --auto-update=false
   tailscale update --version=1.104.7
   ```

Cuando salga una versión corregida, vuelve a actualizar con `tailscale update` y `tailscale set --auto-update=true`.

**El celular deja de recibir después de un rato.**
Quita la restricción de batería de Futari **y también de Tailscale**. Xiaomi, Samsung, Huawei y otras marcas tienen además un ahorro propio: busca "inicio automático" o "apps en suspensión" y permite las dos apps.

**"No se pudo abrir el puerto 47823".**
Otro programa lo usa. Cambia el puerto en **Ajustes** y pásale tu código nuevo a la otra persona, para que actualice tu dirección.

**"El archivo es demasiado grande para su dispositivo".**
Los celulares aceptan hasta 100 MB por archivo. Recorta el video o bájale la calidad.

**"No te tiene en sus contactos".**
La otra persona tiene que agregarte con tu código (paso 5).

**"Rechazó el archivo (¿cambió de dispositivo o reinstaló la app?)".**
Ahora tiene una clave nueva. Quítala de tus contactos y agrégala con su código nuevo.

**Una foto no se ve en Windows.**
Las fotos HEIC necesitan la extensión "HEIF Image Extensions" de la Microsoft Store.

**El APK nuevo no se instala encima del anterior.**
Está firmado con otra clave. Genera el APK en la misma PC que la vez anterior. No desinstales la app para resolverlo: perderías la bóveda.
