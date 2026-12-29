<div align="center">

<img src="Assets/SunoSync.png" alt="SunoSync" width="110">

# SunoSync

**Tu canción de Suno, visible en Discord.**  
Sin bots. Sin tokens. Solo Rich Presence local.

[![Release](https://img.shields.io/github/v/release/aariidev/DSsunoSync?style=for-the-badge&label=RELEASE&color=bd55ff)](https://github.com/aariidev/DSsunoSync/releases/latest)
[![Windows](https://img.shields.io/badge/WINDOWS-10%20%2F%2011-8c63ff?style=for-the-badge&logo=windows)](https://github.com/aariidev/DSsunoSync/releases/latest)
[![Linux](https://img.shields.io/badge/LINUX-APPIMAGE%20%7C%20DEB-36d8d0?style=for-the-badge&logo=linux&logoColor=white)](https://github.com/aariidev/DSsunoSync/releases/latest)
[![Discord](https://img.shields.io/badge/DISCORD-RICH%20PRESENCE-5865F2?style=for-the-badge&logo=discord&logoColor=white)](https://discord.com/developers/docs/topics/rich-presence)
[![Navegadores](https://img.shields.io/badge/BRAVE%20%7C%20CHROME%20%7C%20EDGE-36d8d0?style=for-the-badge&logo=googlechrome&logoColor=10101b)](https://github.com/aariidev/DSsunoSync/releases/latest)

**[⬇ Descargar](https://github.com/aariidev/DSsunoSync/releases/latest)** ·
**[📋 Changelogs](https://github.com/aariidev/DSsunoSync/releases)** ·
**[🐙 Repo](https://github.com/aariidev/DSsunoSync)**

</div>

---

SunoSync conecta lo que estás escuchando en [Suno](https://suno.com) con tu actividad de Discord.  
La app vive en el escritorio, la extensión lee el reproductor del navegador y todo pasa por un puente local (`127.0.0.1`). Nadie más ve tu lista de reproducción. La ventana recuerda su posición y se recentra sola si la guardada queda fuera de los monitores.

Las letras palabra a palabra de [SunoAPI.org](https://sunoapi.org/) son opcionales. Si no hay clave, faltan identificadores o la respuesta no trae tiempos, SunoSync usa la letra sincronizada de LRCLIB; el texto plano estimado solo queda como último recurso.

> Título, artista, portada, progreso y un botón que lleva directo a la canción en Suno.

---

## Qué hace de verdad

| | |
|:---|:---|
| **Reproducción** | Detecta la pista activa, sincroniza letras y sigue el progreso desde el navegador. Hay mini reproductor, historial reciente y copia del enlace de la canción. |
| **Discord** | Publica título, artista, portada y barra de progreso en tu Rich Presence. |
| **Actualizaciones** | Mira GitHub Releases, descarga el instalador en segundo plano y valida el SHA-256 antes de instalar. |
| **Temas** | Diecisiete paletas con atmósferas animadas propias, en un menú propio. La portada tiñe el resto de la UI. |
| **Bandeja** | Icono con menú contextual, tooltip con el tiempo de la canción y atajos para abrir o copiar la pista. Una sola instancia. |
| **Privacidad** | El HTTP solo escucha en loopback. Token por instalación. Sin servidores propios. |

---

## Inicio rápido

### 1. Instala

En Windows, descarga el instalador x64 desde [Releases](https://github.com/aariidev/DSsunoSync/releases/latest) y ejecútalo. El archivo `ArideevSunoPresence-Setup-x64-<versión>.exe` está firmado con el certificado `CN=aarideev` e instala SunoSync en `%LOCALAPPDATA%\Programs\SunoSync`.

Si ya tenías SunoSync 1.4.8, el instalador cierra esa copia, retira el paquete anterior y conserva tus ajustes. Puedes desinstalar SunoSync desde el acceso directo **Desinstalar SunoSync** del menú Inicio o desde Configuración → Aplicaciones.

En Linux, descarga `SunoSync-<versión>-x86_64.AppImage` o `SunoSync-<versión>-amd64.deb`. La AppImage se marca como ejecutable y se abre. El `.deb` se instala con el gestor de paquetes. Los ajustes quedan en `~/.config/Arideev/SunoPresence` y los datos en `~/.local/share/Arideev/SunoPresence`.

| Componente | Requisito |
|:---|:---|
| Sistema | Windows 10 / 11 (x64) o Linux x86_64 |
| Discord | App de escritorio abierta |
| Navegador | Brave, Chrome o Edge |
| Discord Dev Portal | Opcional: SunoSync ya trae su Application ID integrada |

### 2. Discord

1. Abre Discord Desktop y déjalo en segundo plano.
2. SunoSync ya incluye su propia **Application ID**, así que no hay que crear ninguna aplicación.
3. Pulsa **Probar Discord** en Estado si quieres comprobar el canal RPC.
4. Si prefieres usar tu propia Application ID, cámbiala en Configuración.

No hace falta bot ni bot token.

### 3. Extensión

1. En SunoSync abre la **Guía de extensión** (también aparece como segundo paso de la bienvenida).
2. Elige **Chrome**, **Edge** o **Brave** y pulsa **Abrir extensiones de …**.
3. Activa **Modo de desarrollador** y elige **Cargar descomprimida** (en Edge: **Cargar sin empaquetar**).
4. Pega la ruta que SunoSync ya dejó copiada y acepta.
5. En el popup de la extensión: **Conectar con SunoSync**.
6. Permite el acceso local si el navegador lo pide y recarga Suno.

La guía muestra en vivo si la extensión ya está conectada y también abre la carpeta local. SunoSync mantiene los archivos de la extensión sincronizados y la copia local se recarga sola cuando hay archivos nuevos.

La extensión también está preparada para publicarse en **Chrome Web Store** y **Microsoft Edge Add-ons**: la copia de tienda no lleva el token incrustado, sino que se empareja con la app local al abrirse. El paquete se genera con `Scripts/Package-Extension.ps1` y los pasos de subida están en [`BrowserExtension/STORE_PUBLISHING.md`](BrowserExtension/STORE_PUBLISHING.md).

---

## Personalización

Plantillas de texto para las líneas de Discord:

| Variable | Qué pone |
|:---|:---|
| `{cancion}` | Título |
| `{artista}` | Artista |
| `{album}` | Álbum / info asociada |
| `{estado}` | `Reproduciendo` o `En pausa` |

Hay límite de longitud y limpieza automática (nada de saltos de línea ni cadenas vacías).

**Temas:** Rosa noche, Lavanda, Océano, Atardecer, Bosque, Medianoche, Aurora, Cyberpunk, Brasas, Neón Tokio, Synthwave, Escarcha, Oro, Vino, Menta, Luna y Cobre.  
Cada tema lleva su propia atmósfera animada: pétalos, burbujas, rayos de sol, hojas y luciérnagas, estrellas fugaces, auroras, rejillas de neón, brasas, sol synthwave, nieve, polvo dorado, bruma, polen, luna o chispas de cobre (Lucecitas to guapas es exclusivo de desarrollador). La portada de la canción aporta matices al resto y todas las animaciones respetan la preferencia de Windows para reducir el movimiento.

**Letras palabra a palabra:** en Configuración → Letras sincronizadas pega tu clave de SunoAPI.org. Se guarda cifrada con DPAPI. Si no hay clave o Suno no expone el ID de tarea, SunoSync busca una letra sincronizada en LRCLIB antes de aceptar un texto plano estimado: lee también LRC mejorado con tiempos por palabra, conserva esos tiempos y los finales de línea en la caché, y si el artista de Suno no coincide busca por título y elige el resultado por duración, título y artista.

**Letras en vivo:** la tarjeta de letras sigue el tema activo con brillo, línea anterior y siguiente, barra de progreso de la línea actual y palabras individuales que cambian de color, tamaño y halo. Las listas de letras del reproductor y de pantalla completa animan la entrada de las líneas y destacan la activa con una barra luminosa y un fondo del color del tema. Un pulso rítmico derivado de la sincronización hace latir la palabra activa, la línea actual, la tarjeta de letras, la portada, la barra de progreso y la atmósfera del tema (también en el mini reproductor y en las letras flotantes), con destellos y un ecualizador animado en la cabecera. Las letras de SunoSync se encienden como un cartel de neón al abrir la app: primero «Suno», luego «Sync», con un parpadeo breve, brillo estable con respiración lenta y un destello que recorre la palabra cada pocos segundos. El logo nuevo (`Assets/SunoSync.png`) aparece en la pantalla principal, en la esquina superior izquierda junto a «SunoSync», en el instalador, en el actualizador y en los avisos de actualización. La extensión envía la posición cada ~70 ms y el reloj interno compensa la latencia de captura, las pausas y los seeks; las animaciones respetan la preferencia de movimiento reducido de Windows.

**Aarideev About:** carga tus repos públicos de GitHub, con descripción, lenguaje, estrellas y accesos al código / README.

---

## Cómo funciona

```text
Suno (navegador)
      │  Media Session / reproductor
      ▼
Extensión Manifest V3
      │  HTTP loopback · 127.0.0.1:47831  (+ token local)
      ▼
SunoSync (Windows / Linux)
      │  Discord IPC
      ▼
Discord Desktop
```

- La extensión solo habla con el puente local.
- Discord recibe la actividad por IPC, no por internet.
- Las portadas tienen que ser HTTPS y públicas para que Discord las muestre.
- Mientras suena una canción, la extensión muestrea el reproductor cada ~70 ms; SunoSync compensa la latencia con `capturedAtUnixMs` e interpola la posición con un reloj monotónico.

---

## Actualizaciones

Al arrancar (y cada 5 minutos mientras está abierta) comprueba GitHub Releases. El panel de Actualizaciones muestra la hora de la última comprobación.
Si hay versión nueva:

1. Se descarga en segundo plano y se verifica el SHA-256 automáticamente, sin esperar confirmación.
2. Al terminar, SunoSync avisa con «Listo para instalar» (aviso animado con el tema activo).
3. Puedes revisar las novedades e instalar cuando quieras; si lo pospones, la actualización queda lista y disponible en Actualizaciones.

El instalador verificado se conserva en la caché local y se reutiliza si la app se reinicia antes de instalar. El instalador detecta instalaciones previas, cierra la copia en ejecución y conserva las preferencias y los datos personales.

Release publicado:

```text
ArideevSunoPresence-Setup-x64-<versión>.exe
ArideevSunoPresence-Setup-x64-<versión>.exe.sha256
SunoSync-<versión>-x86_64.AppImage
SunoSync-<versión>-x86_64.AppImage.sha256
SunoSync-<versión>-amd64.deb
SunoSync-<versión>-amd64.deb.sha256
```
---

## Extensión

El popup te dice si la app está viva, si hay permiso local, si Suno está enviando datos y qué canción va ahora (con progreso).

Si SunoSync no está abierto, reintenta el último reporte con backoff. No guarda historial de canciones.

La extensión funciona en Chrome, Edge y Brave. La copia local que prepara SunoSync lleva el token del puente incrustado; la versión que se publique en las tiendas pide el token al puente local (`POST http://127.0.0.1:47831/pair`), que solo atiende a orígenes de extensión Chromium y nunca a páginas web, y lo guarda en `chrome.storage.local`. La copia local sigue actualizándose automáticamente junto a la app; la de tienda se actualiza desde el navegador.

### Menú Ari Developer (opcional)

Solo para la cuenta que configures en local:

```powershell
[Environment]::SetEnvironmentVariable(
  "SUNOSYNC_DEVELOPER_DISCORD_USER_ID",
  "<tu ID de usuario de Discord>",
  "User"
)
```

Reinicia SunoSync. El valor se compara con la identidad que llega por IPC; no se envía a ningún sitio.

---

## Compilar

Necesitas:

- Windows 10/11 x64, o Ubuntu 22.04 con WebKitGTK 4.1
- [Node.js 22](https://nodejs.org/)
- [Rust stable](https://rustup.rs/)

```powershell
cd prototype-tauri
npm ci
npm run tauri build -- --no-bundle
```

Salida típica:

```text
prototype-tauri\src-tauri\target\release\SunoSync.exe
```

El workflow de Windows compila esa app, la firma y publica el mismo ejecutable como `ArideevSunoPresence-Setup-x64-<versión>.exe`, junto a su archivo SHA-256. Al abrirlo se instala SunoSync para el usuario actual.

En Linux:

```bash
sudo apt-get install -y libwebkit2gtk-4.1-dev build-essential curl wget file libxdo-dev libssl-dev libayatana-appindicator3-dev librsvg2-dev patchelf libfuse2
cd prototype-tauri
npm ci
npm run tauri build -- --bundles appimage,deb
```

El workflow de Linux publica `SunoSync-<versión>-x86_64.AppImage` y `SunoSync-<versión>-amd64.deb`, cada uno con su SHA-256.

### Firma de releases (opcional)

En `Settings → Secrets and variables → Actions`:

- `WINDOWS_SIGNING_PFX_BASE64`
- `WINDOWS_SIGNING_PFX_PASSWORD`

Si están, el workflow firma la app y el instalador con SHA-256. Si no, el workflow falla para evitar publicar binarios sin firmar.

---

## Privacidad

- Sin bot, sin bot token, sin servidor propio de estado.
- La actividad solo llega a tu Discord Desktop por IPC local.
- La extensión solo necesita acceso a páginas de Suno y al loopback.
- El puente local solo acepta peticiones con origen de extensión; una página web no puede leer el token ni enviar canciones.
- Con SunoAPI.org: se envían clave + IDs de tarea/audio por HTTPS para las letras. **No se sube audio.**
- Sin SunoAPI.org: LRCLIB recibe título, artista y duración.
- La clave se guarda cifrada con DPAPI en tu usuario de Windows. Nunca va en la extensión ni en el repo.

---

## Límites conocidos

- Si Suno cambia Media Session o el reproductor, la detección puede fallar hasta actualizar la extensión.
- La extensión cargada como descomprimida a veces pide pulsar **Recargar**; la Guía de extensión y el popup muestran el estado al momento.
- La publicación en Chrome Web Store y Edge Add-ons requiere las cuentas de desarrollador; hasta entonces la guía instala la copia local extraída en cualquier navegador Chromium.
- Discord solo muestra portadas HTTPS públicas.
- Hace falta Discord Desktop, en Windows o en Linux.

---

<div align="center">

**AARIDEEV · DS SUNOSYNC**

Una escucha. Una presencia. Un mundo por descubrir.

*Proyecto independiente. No afiliado a Discord ni a Suno.*

</div>
