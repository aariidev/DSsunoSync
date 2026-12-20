<div align="center">

<img src="Assets/Arideev.png" alt="Arideev" width="96">

# SunoSync by aarideev

**La escucha de Suno, también en tu perfil de Discord**

[![Última versión](https://img.shields.io/github/v/release/aariidev/DSsunoSync?style=for-the-badge&label=RELEASE&color=bd55ff)](https://github.com/aariidev/DSsunoSync/releases/latest)
[![Windows](https://img.shields.io/badge/WINDOWS-10%20%2F%2011-8c63ff?style=for-the-badge&logo=windows)](https://github.com/aariidev/DSsunoSync/releases/latest)
[![Discord](https://img.shields.io/badge/DISCORD-RICH%20PRESENCE-5865F2?style=for-the-badge&logo=discord&logoColor=white)](https://discord.com/developers/docs/topics/rich-presence)
[![Navegadores](https://img.shields.io/badge/BRAVE%20%7C%20CHROME%20%7C%20EDGE-36d8d0?style=for-the-badge&logo=googlechrome&logoColor=10101b)](https://github.com/aariidev/DSsunoSync/releases/latest)

[Descargar para Windows](https://github.com/aariidev/DSsunoSync/releases/latest) · [Ver changelogs](https://github.com/aariidev/DSsunoSync/releases) · [Abrir en GitHub](https://github.com/aariidev/DSsunoSync)

</div>

---

SunoSync conecta la reproducción de [Suno](https://suno.com) con Discord Rich Presence. No necesita bot ni token de Discord. Las letras por palabra pueden consultarse opcionalmente con el proveedor externo [SunoAPI.org](https://sunoapi.org/) cuando se configura una clave y Suno expone los identificadores necesarios; en caso contrario, LRCLIB busca letras sincronizadas por línea.

> Ver, escuchar y compartir: título, artista, álbum, portada, progreso y botón directo a Suno.

## Vista rápida

| Reproducción | Identidad | Actualización |
|:---|:---|:---|
| Detecta la canción activa, muestra su letra sincronizada y sigue el progreso desde el navegador. | Publica título, artista, portada y progreso en la actividad de Discord. | Compara GitHub Releases, descarga el instalador y valida su SHA-256. |

| Personalización | Escritorio | Privacidad |
|:---|:---|:---|
| Plantillas de texto y once paletas que toman matices de la portada. | Menú y tooltip WPF en la bandeja; puede mostrar una sola instancia. | El puente HTTP escucha solamente en `127.0.0.1`. |

## Novedades destacadas

- **Corrección visual en Aarideev About:** el encabezado ahora muestra únicamente el icono del menú activo, sin superponer el icono del menú anterior.
- **Ambiente basado en la portada:** fondo, brillo, marco y acentos se adaptan a la obra actual.
- **Vinilo animado:** indicadores visuales mientras la reproducción está activa.
- **Temas visuales:** once paletas, con fondos animados para Aurora, Cyberpunk, Neón Tokio y Synthwave.
- **Instancia única:** evita abrir varias copias de SunoSync a la vez.
- **Centro de actualizaciones:** su propio menú y ventana temática muestran notas, progreso de descarga y estado; valida SHA-256 antes de instalar. La comprobación automática avisa al detectar una nueva versión.
- **Avisos de actualización integrados:** un globo propio, animado y con el tema seleccionado aparece al detectar una nueva versión; desde él puedes abrir las notas y las opciones de instalación.
- **Aarideev About:** sección temática que carga los repositorios públicos del perfil y ofrece accesos al código y al README de cada proyecto.
- **Extensión con diagnóstico en vivo:** revisa la app, el permiso local, la señal de Suno y la última canción; muestra su progreso en el popup y reintenta el último reporte si la app no responde.
- **Identidad visual renovada:** el conector del navegador incluye iconos de SunoSync en la barra y en la ficha de extensiones; recárgalo tras actualizar para verlos.
- **Diálogos animados:** ajustes, utilidades y changelog comparten una salida suave al guardar, cancelar, pulsar × o Escape.
- **Centro de funciones:** un panel animado reúne accesos a la canción activa, copia de título y artista, prueba de Discord, ajustes visuales y diagnóstico privado.
- **Menú Ari Developer opcional:** panel privado con icono `</>` y herramientas de diagnóstico, prueba RPC, reinicio del puente, carpetas de soporte y copia de información técnica sin secretos; solo aparece para la cuenta configurada localmente.
- **Navegación por paneles:** reproductor, estado, funciones, configuración y Ari Dev Tools tienen accesos directos con iconos distintivos; cada panel organiza sus acciones en secciones desplegables animadas.
- **Prioridad moderada:** SunoSync usa la clase de proceso `AboveNormal` sin requerir privilegios de administrador ni alterar el programador de inicio de Windows.
- **Puente local autenticado:** cada instalación genera un token privado para autorizar los reportes de la extensión y limita conexiones simultáneas y solicitudes lentas.
- **Letras en tiempo real:** sincroniza y anima cada palabra con SunoAPI.org cuando hay clave e identificadores disponibles; si no, usa LRCLIB como alternativa por línea.
- **Bandeja nativa de WPF:** menú contextual acorde al tema y tooltip que muestra la canción actual; doble clic abre la ventana.
- **Vista de letras con MVVM:** mantiene la carga, el estado y la sincronización de letras fuera de la ventana principal.
- **Instalador temático e inteligente:** interfaz en tonos oscuros y acentos SunoSync; detecta instalaciones existentes, evita downgrades, permite reinstalar la misma versión y cierra la app para actualizar.

## Inicio rápido

### 1. Instala SunoSync

Descarga el último instalador desde [GitHub Releases](https://github.com/aariidev/DSsunoSync/releases/latest) y ejecútalo.

Compatibilidad:

| Componente | Requisito |
|:---|:---|
| Sistema | Windows 10 u 11, x64 |
| Discord | Aplicación de escritorio abierta |
| Navegador | Brave, Chrome o Edge |
| Discord Developer Portal | Una Application ID propia |

### 2. Configura Discord

1. Crea una aplicación en el [Discord Developer Portal](https://discord.com/developers/applications).
2. Copia su **Application ID**.
3. Pega el ID en SunoSync y activa **Rich Presence**.
4. Usa **Probar conexión con Discord** para validar el canal RPC.

No se necesita bot ni bot token.

### 3. Conecta el navegador

1. Abre `brave://extensions`, `chrome://extensions` o `edge://extensions`.
2. Activa **Modo de desarrollador**.
3. Pulsa **Cargar descomprimida**.
4. Selecciona la carpeta abierta por SunoSync al usar **Configurar extensión**.
5. Abre el popup de la extensión y pulsa **Conectar con SunoSync**.
6. Permite el acceso local si el navegador lo solicita.
7. Recarga Suno y reproduce una canción.

## Personalización

SunoSync permite modificar las plantillas que muestran las líneas de Discord.

| Variable | Descripción |
|:---|:---|
| `{cancion}` | Título de la canción |
| `{artista}` | Nombre del artista |
| `{album}` | Álbum o información asociada |
| `{estado}` | `Reproduciendo` o `En pausa` |

Las plantillas tienen límites de longitud y una limpieza automática para evitar saltos de línea o texto vacío.

También puedes elegir entre **Rosa noche**, **Lavanda**, **Océano**, **Atardecer**, **Bosque**, **Medianoche**, **Aurora**, **Cyberpunk**, **Brasas**, **Neón Tokio** y **Synthwave**. Algunos fondos cambian de color suavemente, y la portada activa añade matices a la paleta.

La sección **Aarideev About** consulta los repositorios públicos del perfil de GitHub al abrirla. Cada tarjeta muestra su descripción y actividad, con accesos para abrir el repositorio o su README en GitHub. La lista se actualiza manualmente desde el propio panel.

Para activar la sincronización palabra a palabra, introduce tu clave de SunoAPI.org en **Configuración → Letras sincronizadas**. La clave se cifra con DPAPI para el usuario actual de Windows. SunoAPI.org es un proveedor externo, no una API oficial de Suno, y puede requerir créditos. Si la página no expone el identificador de tarea, SunoSync recurre a LRCLIB automáticamente.

## Cómo funciona

```text
Suno
  │ Media Session / reproductor
  ▼
Extensión Manifest V3
  │ HTTP loopback · 127.0.0.1:47831
  ▼
SunoSync para Windows
  │ Discord IPC
  ▼
Discord Desktop
```

- La extensión se integra en Suno y entrega el estado de reproducción.
- El puente local solo acepta tráfico de loopback.
- Discord recibe la actividad mediante su canal IPC local.
- Las portadas externas deben usar HTTPS y ser accesibles públicamente.

## Actualizaciones

SunoSync consulta GitHub Releases al iniciar y, mientras permanece abierto, cada 30 minutos. El menú **Actualizaciones** reúne la versión instalada, el estado, el progreso, la búsqueda manual y la instalación pendiente. Si detecta una versión nueva, aparece un globo animado con el tema activo; al abrirlo, puedes consultar las notas y decidir si quieres actualizar. Al aceptar, descarga el instalador x64, valida su SHA-256, lo instala y vuelve a abrir la aplicación. El globo no se repite durante esa sesión; en el próximo inicio se vuelve a comprobar si hay una versión pendiente.

La descarga se verifica con SHA-256 antes de ejecutarse. Después de actualizar:

- El instalador permite cerrar la copia activa de SunoSync.
- Evita instalar versiones inferiores a la ya instalada.
- La nueva copia puede abrirse en primer plano tras finalizar la actualización.

El checksum se publica junto a:

```text
ArideevSunoPresence-Setup-x64-<versión>.exe
ArideevSunoPresence-Setup-x64-<versión>.exe.sha256
```

## Extensión del navegador

El popup comprueba SunoSync y el permiso de red local, informa si Suno está enviando datos y muestra una vista previa de la pista con su progreso de reproducción. Tanto el popup como la app permiten copiar un diagnóstico técnico sin título ni artista.

La extensión conserva en `storage.session` el estado más reciente por pestaña de Suno y el último envío pendiente. Si SunoSync no está abierto, reintenta el reporte más reciente con esperas crecientes; no acumula un historial de canciones. La app y la extensión avisan si sus versiones no coinciden. Tras actualizar los archivos de la extensión integrada, recárgala en `brave://extensions`, `chrome://extensions` o `edge://extensions`.

Para habilitar el menú Ari Developer en tu equipo, configura una variable de entorno de usuario con tu ID de Discord y reinicia SunoSync:

```powershell
[Environment]::SetEnvironmentVariable("SUNOSYNC_DEVELOPER_DISCORD_USER_ID", "<tu ID de usuario de Discord>", "User")
```

El valor se lee localmente y se compara con la identidad recibida por Discord IPC; SunoSync no lo transmite a ningún servicio remoto.

## Compilar desde el código

Requisitos:

- Windows 10 u 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Inno Setup 6 o 7](https://jrsoftware.org/isinfo.php)

Compilar el instalador:

```powershell
.\Scripts\Build-Windows.ps1
```

Compilar solo la aplicación:

```powershell
.\Scripts\Build-Windows.ps1 -SkipInstaller
```

Salidas principales:

```text
publish\ArideevSunoPresence.exe
dist\ArideevSunoPresence-Setup-x64-<versión>.exe
```

## Firma de releases

El workflow de GitHub puede firmar el ejecutable y el instalador con un certificado PFX.

Configura estos secretos en `Settings → Secrets and variables → Actions`:

- `WINDOWS_SIGNING_PFX_BASE64`
- `WINDOWS_SIGNING_PFX_PASSWORD`

Si existen, el workflow firma ambos binarios con SHA-256. Si no existen, puede publicar una versión unsigned con advertencia en el log.

## Privacidad

- No usa bot ni bot token.
- No envía el estado de reproducción a un servidor propio.
- El contenido de la escucha se comparte solamente con la instancia local de Discord.
- La extensión solicita acceso a las páginas de Suno y al puente local.
- Cuando está configurado, la clave y los identificadores de tarea/audio se envían por HTTPS a SunoAPI.org para recuperar las letras por palabra; no se sube el audio.
- Si SunoAPI.org no está configurado o faltan identificadores, LRCLIB recibe el título, artista y duración para buscar letras por línea.
- La clave se guarda cifrada con DPAPI en la configuración local del usuario; nunca se incluye en la extensión ni en el repositorio.

## Límites conocidos

- Los cambios de Suno en Media Session o en el reproductor pueden alterar la detección.
- Una extensión cargada como descomprimida puede requerir pulsar **Recargar**.
- Discord solo muestra imágenes externas que sean públicas y accesibles mediante HTTPS.
- SunoSync requiere Windows y Discord Desktop.

---

<div align="center">

**AARIDEEV · DS SUNOSYNC**

Una escucha. Una presencia. Un mundo por descubrir.

*Proyecto independiente; no afiliado oficialmente con Discord ni con Suno.*

</div>
