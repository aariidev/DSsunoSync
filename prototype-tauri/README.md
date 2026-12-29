# SunoSync

SunoSync 1.6.1.1 conecta lo que suena en Suno con Discord y muestra la letra en vivo. Esta carpeta contiene la aplicación de escritorio, el asistente de bienvenida con guía para Chrome, Edge y Brave, y la extensión preparada para Chrome Web Store y Edge Add-ons.

Las letras brillan y laten al ritmo de la canción: la línea activa, la palabra en curso, la tarjeta de letras y la atmósfera del tema (además del mini reproductor y las letras flotantes) reaccionan al pulso rítmico de cada tema, respetando la preferencia de movimiento reducido. La detección de letras entiende LRC mejorado con tiempos por palabra, conserva esos tiempos en la caché y elige en LRCLIB por duración, título y artista aunque el artista de Suno sea un handle. Las listas de letras del reproductor y de pantalla completa animan la entrada de las líneas y resaltan la línea activa.

El logo de las letras de SunoSync funciona como un cartel de neón: al terminar la pantalla de inicio, las letras se encienden en orden (Suno → Sync) con un breve parpadeo, después mantienen un brillo suave con respiración lenta y un destello que recorre la palabra cada pocos segundos. El icono de la app es la nueva ilustración de `Assets/SunoSync.ico` (ventana, ejecutable, bandeja e instaladores) y se usa también como logo en la pantalla principal, la esquina superior izquierda junto a «SunoSync», el instalador, el actualizador y los avisos de actualización; permanece quieto y, con movimiento reducido activado, las letras aparecen encendidas y sin animación.

## Arranque

```powershell
cd E:\aarideevsunopresence\prototype-tauri
npm install
npm run tauri dev
```

Compilación release:

```powershell
npm run tauri build -- --no-bundle
```

El ejecutable queda en `src-tauri\target\release\SunoSync.exe`.

El instalador publicado es `ArideevSunoPresence-Setup-x64-1.6.1.1.exe`. Al abrirlo se copia la app a `%LOCALAPPDATA%\Programs\SunoSync`.

La guía de extensión está integrada en la app (bienvenida y Estado → **Guía de extensión**) y cubre Chrome, Edge y Brave. El ZIP de tienda se genera desde la raíz del repo con `.\Scripts\Package-Extension.ps1`; los pasos de publicación están en `BrowserExtension/STORE_PUBLISHING.md`.

## Linux

En Linux la app usa `~/.config/Arideev/SunoPresence` y `~/.local/share/Arideev/SunoPresence`. Discord se conecta por el socket `discord-ipc`.

La compilación de Linux se hace en Ubuntu 22.04:

```bash
sudo apt-get install -y libwebkit2gtk-4.1-dev build-essential curl wget file libxdo-dev libssl-dev libayatana-appindicator3-dev librsvg2-dev patchelf
npm ci
npm run tauri build -- --bundles appimage,deb
```

Los paquetes salen en `src-tauri/target/release/bundle/`. El flujo `.github/workflows/release-linux.yml` genera `SunoSync-<versión>-x86_64.AppImage` y `SunoSync-<versión>-amd64.deb`.
