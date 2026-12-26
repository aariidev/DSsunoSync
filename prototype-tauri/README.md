# SunoSync

SunoSync 1.6.0 conecta lo que suena en Suno con Discord y muestra la letra en vivo. Esta carpeta contiene la aplicación de escritorio.

Las letras brillan y laten al ritmo de la canción: la línea activa, la palabra en curso, la tarjeta de letras y la atmósfera del tema (además del mini reproductor y las letras flotantes) reaccionan al pulso rítmico de cada tema, respetando la preferencia de movimiento reducido.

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

El instalador publicado es `ArideevSunoPresence-Setup-x64-1.6.0.exe`. Al abrirlo se copia la app a `%LOCALAPPDATA%\Programs\SunoSync`.

## Linux

En Linux la app usa `~/.config/Arideev/SunoPresence` y `~/.local/share/Arideev/SunoPresence`. Discord se conecta por el socket `discord-ipc`.

La compilación de Linux se hace en Ubuntu 22.04:

```bash
sudo apt-get install -y libwebkit2gtk-4.1-dev build-essential curl wget file libxdo-dev libssl-dev libayatana-appindicator3-dev librsvg2-dev patchelf
npm ci
npm run tauri build -- --bundles appimage,deb
```

Los paquetes salen en `src-tauri/target/release/bundle/`. El flujo `.github/workflows/release-linux.yml` genera `SunoSync-<versión>-x86_64.AppImage` y `SunoSync-<versión>-amd64.deb`.
