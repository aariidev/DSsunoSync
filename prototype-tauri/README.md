# SunoSync

SunoSync 1.5.7 conecta lo que suena en Suno con Discord y muestra la letra en vivo. Esta carpeta contiene la aplicación de escritorio.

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

El instalador publicado es `ArideevSunoPresence-Setup-x64-1.5.7.exe`. Al abrirlo se copia la app a `%LOCALAPPDATA%\Programs\SunoSync`.

## Linux

En Linux la app usa `~/.config/Arideev/SunoPresence` y `~/.local/share/Arideev/SunoPresence`. Discord se conecta por el socket `discord-ipc`.

La compilación de Linux se hace en Ubuntu 22.04:

```bash
sudo apt-get install -y libwebkit2gtk-4.1-dev build-essential curl wget file libxdo-dev libssl-dev libayatana-appindicator3-dev librsvg2-dev patchelf
npm ci
npm run tauri build -- --bundles appimage,deb
```

Los paquetes salen en `src-tauri/target/release/bundle/`. El flujo `.github/workflows/release-linux.yml` genera `SunoSync-<versión>-x86_64.AppImage` y `SunoSync-<versión>-amd64.deb`.
