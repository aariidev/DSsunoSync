# Publicar SunoSync Connector en Chrome Web Store y Edge Add-ons

La extensión de tienda no lleva el token del puente incrustado: al arrancar pide el token a SunoSync con `POST http://127.0.0.1:47831/pair`, que solo responde a orígenes `chrome-extension://` válidos, y lo guarda en `chrome.storage.local`. El mismo `.zip` sirve para Chrome Web Store y Microsoft Edge Add-ons.

La copia local que extrae la app sigue funcionando en Chrome, Edge, Brave y cualquier navegador Chromium sin pasar por tienda; esta guía es solo para publicar la versión de tienda.

## 1. Generar el `.zip`

Desde la raíz del repo:

```powershell
.\Scripts\Package-Extension.ps1
```

Esto crea `dist/SunoSync-Extension-<version>.zip` (versión leída de `syncversion`) con el manifest ya versionado, sin BOM, y sin archivos de documentación. El script comprueba que `background.js` conserve el marcador del token para el emparejamiento con la app.

## 2. Subir a Chrome Web Store

1. Entra en [Chrome Web Store Developer Dashboard](https://chrome.google.com/webstore/devconsole). La cuenta de desarrollador tiene un pago único de 5 $.
2. Sube `dist/SunoSync-Extension-<version>.zip` como paquete nuevo.
3. Justificación de permisos (para el formulario de revisión):
   - **`storage`**: guarda en `chrome.storage.local` el token de emparejamiento local con la app de escritorio y en `chrome.storage.session` el estado de la pestaña activa.
   - **`alarms`**: reintenta el envío al puente local si la app de escritorio se abre después que el navegador.
   - **Host permissions (`suno.com`, `studio-api.prod.suno.com`, `http://127.0.0.1:47831/*`)**: lee el reproductor y la letra sincronizada en Suno y los envía únicamente a la app local en `127.0.0.1:47831`.
4. Propósito único: conectar el reproductor de Suno con SunoSync by aarideev en el mismo equipo.
5. Política de privacidad: ningún dato se envía a servidores externos; todo sale solo hacia `127.0.0.1:47831` en el equipo del usuario.
6. En la ficha de la tienda, usa el nombre **SunoSync Connector by aarideev** y los iconos de `BrowserExtension/icons`.

## 3. Subir a Microsoft Edge Add-ons

1. Entra en [Partner Center — Microsoft Edge](https://partner.microsoft.com/en-us/dashboard/microsoftedge/overview). El registro es gratuito; solo hace falta una cuenta Microsoft.
2. Sube el mismo `dist/SunoSync-Extension-<version>.zip`.
3. Usa las mismas justificaciones de permisos, propósito único y privacidad.

## 4. Después del primer upload (opcional, recomendado)

Chrome Web Store muestra un ID público para la extensión (Package → *View public key*), y Edge Add-ons asigna el suyo. Cuando ambos IDs existan, se puede añadir el campo `key` al `manifest.json`, reconstruir el ZIP con el script y restringir `/pair` en `bridge.rs` a esos IDs concretos. Mientras tanto, `/pair` solo acepta orígenes de extensión Chromium y las páginas web normales quedan bloqueadas por `Origin` y CORS.

Acuerda también con el usuario la versión y las notas del release antes de publicar; la app se actualiza desde GitHub Releases y la extensión de tienda lo hace desde su propia ficha.
