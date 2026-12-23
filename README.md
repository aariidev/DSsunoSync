<div align="center">

<img src="Assets/Arideev.png" alt="Arideev" width="110">

# SunoSync

**Tu canción de Suno, visible en Discord.**  
Sin bots. Sin tokens. Solo Rich Presence local.

[![Release](https://img.shields.io/github/v/release/aariidev/DSsunoSync?style=for-the-badge&label=RELEASE&color=bd55ff)](https://github.com/aariidev/DSsunoSync/releases/latest)
[![Windows](https://img.shields.io/badge/WINDOWS-10%20%2F%2011-8c63ff?style=for-the-badge&logo=windows)](https://github.com/aariidev/DSsunoSync/releases/latest)
[![Discord](https://img.shields.io/badge/DISCORD-RICH%20PRESENCE-5865F2?style=for-the-badge&logo=discord&logoColor=white)](https://discord.com/developers/docs/topics/rich-presence)
[![Navegadores](https://img.shields.io/badge/BRAVE%20%7C%20CHROME%20%7C%20EDGE-36d8d0?style=for-the-badge&logo=googlechrome&logoColor=10101b)](https://github.com/aariidev/DSsunoSync/releases/latest)

**[⬇ Descargar](https://github.com/aariidev/DSsunoSync/releases/latest)** ·
**[📋 Changelogs](https://github.com/aariidev/DSsunoSync/releases)** ·
**[🐙 Repo](https://github.com/aariidev/DSsunoSync)**

</div>

---

SunoSync conecta lo que estás escuchando en [Suno](https://suno.com) con tu actividad de Discord.  
La app vive en el escritorio, la extensión lee el reproductor del navegador y todo pasa por un puente local (`127.0.0.1`). Nadie más ve tu lista de reproducción.

Las letras palabra a palabra de [SunoAPI.org](https://sunoapi.org/) son opcionales. Si no hay clave, faltan identificadores o la respuesta no trae tiempos, SunoSync usa la letra sincronizada de LRCLIB; el texto plano estimado solo queda como último recurso.

> Título, artista, portada, progreso y un botón que lleva directo a la canción en Suno.

---

## Qué hace de verdad

| | |
|:---|:---|
| **Reproducción** | Detecta la pista activa, sincroniza letras y sigue el progreso desde el navegador. |
| **Discord** | Publica título, artista, portada y barra de progreso en tu Rich Presence. |
| **Actualizaciones** | Mira GitHub Releases, descarga el instalador en segundo plano y valida el SHA-256 antes de instalar. |
| **Temas** | Once paletas con atmósferas animadas propias. La portada tiñe el resto de la UI. |
| **Bandeja** | Icono WPF con menú contextual y tooltip de la canción actual. Una sola instancia. |
| **Privacidad** | El HTTP solo escucha en loopback. Token por instalación. Sin servidores propios. |

---

## Inicio rápido

### 1. Instala

Descarga el instalador x64 desde [Releases](https://github.com/aariidev/DSsunoSync/releases/latest) y ejecútalo. Es el instalador WPF oficial de SunoSync e instala internamente el paquete **MSIX** firmado con la identidad `Arideev.SunoSync` y editor `aarideev`.

Windows pedirá permiso de administrador una vez para confiar en el certificado de firma `CN=aarideev`. La app empaquetada aparece con el editor `aarideev` en el Administrador de tareas y puede desinstalarse desde el acceso directo **Desinstalar SunoSync by aarideev** (recomendado) o desde Configuración → Aplicaciones.

| Componente | Requisito |
|:---|:---|
| Sistema | Windows 10 / 11 (x64) |
| Discord | App de escritorio abierta |
| Navegador | Brave, Chrome o Edge |
| Discord Dev Portal | Una Application ID propia |

### 2. Discord

1. Crea una aplicación en el [Developer Portal](https://discord.com/developers/applications).
2. Copia el **Application ID**.
3. Pégalo en SunoSync y activa Rich Presence.
4. Pulsa **Probar conexión** para comprobar el canal RPC.

No hace falta bot ni bot token.

### 3. Extensión

1. Abre `brave://extensions`, `chrome://extensions` o `edge://extensions`.
2. Activa **Modo de desarrollador**.
3. **Cargar descomprimida** → elige la carpeta que abre SunoSync con **Configurar extensión**.
4. En el popup de la extensión: **Conectar con SunoSync**.
5. Permite el acceso local si el navegador lo pide.
6. Recarga Suno y reproduce algo.

SunoSync sincroniza los archivos de la extensión al iniciar y, desde la v1.1.7, el conector comprueba la versión de la app y se recarga automáticamente cuando hay archivos nuevos. Si actualizas desde una versión anterior a la v1.1.7, recarga la extensión manualmente una vez desde la página de extensiones para activar esta función.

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

**Temas:** Rosa noche, Lavanda, Océano, Atardecer, Bosque, Medianoche, Aurora, Cyberpunk, Brasas, Neón Tokio y Synthwave.  
Cada tema lleva su propia atmósfera animada: pétalos, burbujas, rayos de sol, hojas y luciérnagas, estrellas fugaces, auroras, rejillas de neón, brasas, sol synthwave o barrido RGB (Corsair RGB es exclusivo de desarrollador). La portada de la canción aporta matices al resto y todas las animaciones respetan la preferencia de Windows para reducir el movimiento.

**Letras palabra a palabra:** en Configuración → Letras sincronizadas pega tu clave de SunoAPI.org. Se guarda cifrada con DPAPI. Si no hay clave o Suno no expone el ID de tarea, SunoSync busca una letra sincronizada en LRCLIB antes de aceptar un texto plano estimado.

**Letras en vivo:** la tarjeta de letras sigue el tema activo con brillo, línea anterior y siguiente, barra de progreso de la línea actual y palabras individuales que cambian de color, tamaño y halo al ritmo de la canción. La extensión envía la posición cada ~70 ms y el reloj interno compensa la latencia de captura, las pausas y los seeks; las animaciones respetan la preferencia de movimiento reducido de Windows.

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
SunoSync (Windows)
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

El instalador verificado se conserva en la caché local y se reutiliza si la app se reinicia antes de instalar. El instalador detecta instalaciones previas, evita downgrades y cierra la copia en ejecución si hace falta. Al actualizar, instala la nueva versión del paquete MSIX conservando las preferencias y los datos personales.

Release publicado:

```text
ArideevSunoPresence-Setup-x64-<versión>.exe
ArideevSunoPresence-Setup-x64-<versión>.exe.sha256
```

---

## Changelog & Bugfixes

Notas resumidas de las últimas versiones. El detalle completo está en cada [release](https://github.com/aariidev/DSsunoSync/releases).

### v1.3.6 — Letras precisas y visuales
- **Sincronización real:** la letra sincronizada de LRCLIB ahora tiene prioridad sobre el texto plano estimado de Suno. LRCLIB y el clip de Suno se consultan en paralelo y una fuente estimada solo se usa si no hay nada mejor.
- **Reloj más reactivo:** las derivas de 100 ms o más se corrigen al instante y las menores convergen en unas pocas muestras; la posición compensa la latencia de captura sin saltos visibles.
- **Extensión más rápida y ligera:** envía la posición cada ~70 ms (antes ~350 ms), evita recorridos pesados del DOM en cada muestra y deja de escribir en el almacenamiento y actualizar el badge en cada reporte sano.
- **Tarjeta de letras renovada:** diseño temático más grande con línea actual destacada, palabras animadas con color, negrita, escala y halo, líneas anterior y siguiente con transiciones y barra de progreso de la línea actual.
- **LRC más completo:** se procesan metadatos `[offset:…]` y minutos de una a tres cifras. El temporizador de letras pasa a 33 ms y todas las animaciones siguen respetando `SystemParameters.ClientAreaAnimation`.

### v1.3.5 — Temas vivos y atmósferas animadas
- Se renovaron las once paletas (fondos, paneles, bordes, acentos y brillos) con colores más ricos y coherentes en toda la app, incluido Corsair RGB.
- Cada tema estrena su propia atmósfera animada sobre el fondo: pétalos, burbujas, rayos de sol, hojas y luciérnagas, estrellas fugaces, auroras, rejillas de neón, brasas, sol synthwave y barrido RGB.
- Nuevas animaciones en el ecualizador, la entrada de la ventana, los diálogos y las transiciones de tema; los brillos ambientales y la sombra del panel siguen el color de cada tema y todo respeta `SystemParameters.ClientAreaAnimation`.
- El selector de temas muestra vistas previas con degradados, reacciona al hover y resalta la tarjeta activa con brillo y escala animada. Se corrigió el recurso de la animación Lottie que impedía abrir Ajustes en compilaciones locales.

### v1.3.4 — Instalador WPF con MSIX integrado
- El instalador WPF oficial incorpora el paquete MSIX firmado y lo instala con identidad `Arideev.SunoSync` y editor `aarideev`. Es el único instalador publicado en la release.
- La instalación y la desinstalación piden elevación solo para confiar en el certificado de firma `CN=aarideev` en el equipo; la desinstalación retira esa confianza.
- Migra instalaciones clásicas conservando preferencias y datos personales, mantiene las actualizaciones automáticas y el inicio con Windows en la app empaquetada.

### v1.3.3 — Paquete MSIX
- Se publicó `ArideevSunoPresence-x64-<versión>.msix` firmado con el certificado de `aarideev`, con identidad de paquete `Arideev.SunoSync` y editor `aarideev` para Windows. Desde v1.3.4 el MSIX viaja integrado en el instalador WPF.

### v1.3.2 — Confianza del certificado en el instalador
- El instalador agrega el certificado público de firma de `aarideev` a `CurrentUser\Root` y `CurrentUser\TrustedPublisher`, y lo quita al desinstalar, para que Windows confíe en la firma autofirmada de SunoSync.

### v1.3.1 — Correcciones del reproductor
- El tiempo transcurrido de pistas largas ahora muestra las horas y ya no vuelve a `00:00` al superar los 60 minutos.

### v1.3.0 — Proceso SunoSync
- El proceso y ejecutable de la aplicación ahora se llaman `SunoSync`; el instalador también cierra correctamente procesos de versiones anteriores durante la actualización.

### v1.2.9 — Un espacio privado más útil
- **📁 Proyectos:** busca por nombre, notas o enlace, marca cada idea como idea, en curso o listo, fíjala arriba, duplícala y copia sus notas. Sigue guardado solo en este usuario de Windows.
- **🧰 Caja de herramientas:** el conversor de texto ahora formatea JSON, codifica y decodifica Base64, cuenta caracteres, palabras y líneas, y calcula un hash SHA-256. Todo ocurre en el equipo.

### v1.2.8 — Tu espacio privado y una extensión renovada
- **🧭 SunoSync Connector renovado:** el popup adopta el tema activo de la aplicación y muestra la canción actual con acceso directo a Suno.
- **📁 Proyectos:** organiza ideas con nombre, descripción, notas y enlace principal; se guardan localmente en tu usuario de Windows.
- **🧰 Caja de herramientas:** convierte texto, genera códigos QR en PNG y crea plantillas de código editables para distintos lenguajes, todo en el equipo.

### v1.2.7 — Acabado final del reproductor
- **🎨 Reproductor más limpio:** el indicador `EN ESPERA` / `EN VIVO` / `EN PAUSA` ya no tiene fondo y destaca solo con texto en negrita.
- **🎵 Estado y duración claros:** el reproductor distingue reproducción y pausa, y muestra correctamente las horas en pistas largas.
- **🧭 Centro de menús renovado:** acceso con un engranaje propio y atajo `ESC · cerrar` sin fondo.
- **📦 Instalación con identidad SunoSync:** instalador WPF animado con logo, progreso y accesos directos; reemplaza Inno Setup, permite instalación silenciosa y migra instalaciones anteriores.
- **🔄 Actualizaciones más seguras:** descarga en segundo plano, verificación SHA-256 y reutilización del instalador listo para instalar.

### v1.2.6 — Bugfixes y limpieza visual
- El reproductor muestra un indicador de reproducción neutro en lugar del nombre de la plataforma.
- Las pistas de una hora o más muestran la duración con horas, sin volver a `00:00`.
- El atajo `ESC · cerrar` del Centro de menús ya no tiene fondo y conserva el énfasis en negrita.
- El botón para abrir el Centro de menús tiene un icono de engranaje distinto al de Configuración.

### v1.2.5 — Actualizaciones silenciosas y centro de menús
- **Actualizaciones en segundo plano:** al detectar una versión nueva se descarga y se verifica con SHA-256 sin esperar confirmación; el instalador queda en la caché local y se avisa con «Listo para instalar».
- El aviso y el centro de Actualizaciones muestran la actualización ya descargada y lista para instalar y reiniciar; si se pospone, el botón «Instalar actualización y reiniciar» sigue disponible.
- **Nueva pantalla de menús:** el reproductor queda como pantalla principal y todos los menús (Configuración, Reproductor, Estado del sistema, Actualizaciones, Notificaciones, Más funciones, Aarideev About y Ari Dev Tools) se reúnen en un centro desplegable.
- El centro de menús se abre desde un engranaje flotante en el lado derecho (centrado verticalmente) con una animación de revelado circular; el mismo engranaje o `Escape` lo cierran.

### v1.2.4 — Letras más sincronizadas
- Nueva sincronización en tiempo real de las letras con la canción.
- La extensión envía la posición cada ~350 ms mientras suena (antes cada 1,5 s) y notifica seeks, pausas y cambios de pista al instante.
- Nuevo reloj de reproducción (`PlaybackClock`) que compensa la latencia de la extensión, usa un reloj monotónico y suaviza pequeñas derivas sin saltos.
- El temporizador de letras se actualiza cada 40 ms (antes 100 ms) y las transiciones de línea y palabra son más rápidas.
- Al terminar de cargar una letra se usa la posición actual real en lugar de la posición inicial de la pista.
- La palabra activa se mantiene resaltada durante los micro-silencios entre palabras.
- **Importante:** recarga la extensión una vez desde `brave://extensions`, `chrome://extensions` o `edge://extensions` y recarga Suno con Ctrl+R para aplicar el nuevo ritmo de envío.

### v1.1.9 — Fondos animados por tema
- Los once temas tienen un fondo ambiental animado propio, con halos y paletas en movimiento lento.
- Las animaciones respetan la preferencia de movimiento de Windows.

### v1.1.10 — Centro de actualizaciones renovado
- El centro y los avisos de actualización estrenan una estética unificada en tonos índigo y violeta.
- Se mejoran la legibilidad, los fondos, los botones y la barra de progreso del actualizador.

### v1.2.1 — Corsair RGB exclusivo
- Nuevo tema RGB inspirado en CORSAIR, con arcoíris animado en fondos, acentos, botones y menús.
- Solo aparece para la cuenta autorizada con `SUNOSYNC_DEVELOPER_DISCORD_USER_ID`, la misma configuración local que Ari Dev Tools.
- El efecto respeta la preferencia de movimiento reducido de Windows.
- Incluye las transiciones escalonadas de la ventana principal y el halo animado de la portada.

### v1.2.2 — Aura cuadrada para la portada
- Se elimina el disco y los anillos circulares detrás de la carátula.
- El pulso de color pasa a envolver el marco cuadrado de la portada como un aura suave.

### v1.2.0 — Centro de actualizaciones renovado
- El instalador y el centro de actualizaciones reciben una renovación visual.

### v1.1.8 — Actualizaciones cada 5 minutos
- La app comprueba GitHub al iniciar y cada cinco minutos.
- El panel de Actualizaciones indica cuándo se realizó la última comprobación.
- La extensión también comprueba cada cinco minutos si la app tiene archivos nuevos para sincronizar.

### v1.1.7 — Actualización automática de la extensión
- La app sincroniza los archivos de la extensión integrada al iniciar.
- La extensión comprueba la versión de la app cada cinco minutos y se recarga sola al detectar archivos nuevos.
- Al actualizar desde una versión anterior a 1.1.7, hay que recargar la extensión manualmente una vez para activar esta función.

### v1.1.6 — Correcciones visuales
- **Bugfix:** el icono del encabezado se duplicaba al entrar en *Aarideev About*. Ahora solo se muestra el del menú activo.

### v1.1.5 — Aarideev About + avisos temáticos
- Nueva sección *Aarideev About*: repos públicos del perfil, tarjetas con descripción / estrellas / forks y enlaces directos.
- Globo de actualización propio (animado, con el tema de la app). Una vez por sesión.

### v1.1.4 — Aviso temático
- El aviso de nueva versión deja de usar el globo nativo de Windows (salía duplicado y fuera de estilo).
- Ahora es ventana temática de SunoSync, con notas y botones de acción.

### v1.1.3 — Actualizador temático
- Instalador con UI oscura y acentos de SunoSync.
- Centro de actualizaciones unificado (estado, progreso, notas, instalación pendiente).
- SHA-256 obligatorio antes de instalar.
- Ari Dev Tools: caché de instaladores, info de entorno sin secretos, acceso al repo.

### v1.1.2 — Temas y extensión
- Fondo ambiental más ligado a la portada.
- Nuevos temas: **Neón Tokio** y **Synthwave** (animados).
- *Cyber* renombrado a *Cyberpunk* (preferencias antiguas siguen valiendo).
- Popup de la extensión: barra de progreso animada + tiempo.

### v1.1.0 — Navegación
- Paneles independientes: Reproductor, Estado, Más funciones, Configuración, Ari Dev Tools.
- Submenús plegables con animación.
- Ari Dev Tools solo visible si la identidad Discord coincide con la variable local.

### v1.0.7 / v1.0.6 — Ari Developer
- Menú de herramientas locales (diagnóstico, prueba RPC, reinicio del puente, carpetas, etc.).
- El ID de Discord ya no va en el código: se configura con variable de entorno de usuario.

### v1.0.5 y anteriores
- Centro de funciones, iconos del conector, bandeja WPF, letras sincronizadas, puente autenticado, instancia única…

---

## Extensión

El popup te dice si la app está viva, si hay permiso local, si Suno está enviando datos y qué canción va ahora (con progreso).

Si SunoSync no está abierto, reintenta el último reporte con backoff. No guarda historial de canciones.  
Desde la v1.1.7, los archivos y la extensión se actualizan automáticamente junto a la app. Si vienes de una versión anterior, recarga la extensión una vez desde la página de extensiones para activar la actualización automática; esta comprobación se realiza cada cinco minutos.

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

- Windows 10/11 x64  
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)  

```powershell
# App + MSIX + instalador WPF (el instalador embebe el MSIX)
.\Scripts\Build-Windows.ps1

# Solo la app
.\Scripts\Build-Windows.ps1 -SkipInstaller

# Compilación por pasos (requiere publish\SunoSync.exe)
.\Scripts\Build-Msix.ps1
.\Scripts\Build-Installer.ps1
```

Salida típica:

```text
publish\SunoSync.exe
dist\ArideevSunoPresence-x64-<versión>.msix
dist\ArideevSunoPresence-Setup-x64-<versión>.exe
```

El MSIX requiere Windows SDK (`makeappx.exe`) y el instalador lo embebe como recurso. Para firmar localmente, pasa `-SignToolPath` y `-SigningThumbprint` a `Build-Windows.ps1` o a los scripts por pasos; el workflow de release firma la app, el MSIX, el desinstalador integrado y el instalador automáticamente. No requiere Inno Setup: el instalador WPF usa la identidad visual de SunoSync, confía en el certificado de `aarideev`, instala el MSIX, administra accesos directos y migra instalaciones anteriores.

### Firma de releases (opcional)

En `Settings → Secrets and variables → Actions`:

- `WINDOWS_SIGNING_PFX_BASE64`
- `WINDOWS_SIGNING_PFX_PASSWORD`

Si están, el workflow firma la app, el MSIX, el desinstalador integrado y el instalador con SHA-256. Si no, el workflow falla para evitar publicar binarios sin firmar.

---

## Privacidad

- Sin bot, sin bot token, sin servidor propio de estado.
- La actividad solo llega a tu Discord Desktop por IPC local.
- La extensión solo necesita acceso a páginas de Suno y al loopback.
- Con SunoAPI.org: se envían clave + IDs de tarea/audio por HTTPS para las letras. **No se sube audio.**
- Sin SunoAPI.org: LRCLIB recibe título, artista y duración.
- La clave se guarda cifrada con DPAPI en tu usuario de Windows. Nunca va en la extensión ni en el repo.

---

## Límites conocidos

- Si Suno cambia Media Session o el reproductor, la detección puede fallar hasta actualizar la extensión.
- Extensión cargada como descomprimida → a veces hay que pulsar **Recargar**.
- Discord solo muestra portadas HTTPS públicas.
- Solo Windows + Discord Desktop.

---

<div align="center">

**AARIDEEV · DS SUNOSYNC**

Una escucha. Una presencia. Un mundo por descubrir.

*Proyecto independiente. No afiliado a Discord ni a Suno.*

</div>
