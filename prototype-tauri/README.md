# SunoSync

SunoSync 1.5.2 conecta lo que suena en Suno con Discord y muestra la letra en vivo. Esta carpeta contiene la aplicación de escritorio.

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

El instalador publicado es `ArideevSunoPresence-Setup-x64-1.5.2.exe`. Al abrirlo se copia la app a `%LOCALAPPDATA%\Programs\SunoSync`.
