# Rill

[English](README.md) · [简体中文](README.zh-Hans.md) · [日本語](README.ja.md) · Español

Rill es un pequeño mezclador para Windows 11. Junta tu micrófono, el sonido de cualquier aplicación y el del propio equipo, y envía la mezcla a un micrófono virtual. Elige ese micrófono en OBS, Discord, Zoom o cualquier otro programa y oirá la mezcla.

![La ventana de Rill: cuatro fuentes que llegan al micrófono virtual](docs/screenshot.png)

## Qué hace

Una fuente puede ser una aplicación, un micrófono u otro dispositivo de entrada, o todo lo que suena en el equipo. Cada una tiene su volumen (hasta el 150 %), un botón de silencio y un medidor de nivel. La mezcla tiene un volumen general y un limitador que evita que sature.

También capta las aplicaciones que reproducen el sonido desde una página web integrada, como las hechas con Tauri y otras basadas en WebView2. Puedes añadir una aplicación antes de abrirla y Rill la conectará cuando arranque. Si desconectas un dispositivo y lo vuelves a conectar, se recupera solo.

Puedes escuchar la mezcla con tus auriculares. Al cerrar la ventana, Rill sigue en el área de notificación, y puede iniciarse al abrir sesión. La interfaz está en inglés y en chino simplificado.

## Instalación

1. Descarga `Rill-Setup-x.y.z.exe` desde [Releases](../../releases/latest).
2. Ejecútalo. Se instala solo para tu usuario y no pide permisos de administrador. El instalador no está firmado, así que Windows muestra «Windows protegió su PC». Pulsa «Más información» y luego «Ejecutar de todas formas». Si quieres comprobar el archivo antes, la página de la versión indica su SHA-256.
3. Rill envía el sonido a través de [VB-CABLE](https://www.vb-cable.com), un controlador de audio virtual de VB-Audio. Es donationware y no viene incluido con Rill. La primera vez que abras Rill, te explica cómo instalarlo.
4. En el otro programa, elige `CABLE Output (VB-Audio Virtual Cable)` como micrófono.

## Conviene saber

- La aplicación que captas sigue sonando por tus altavoces. Windows no permite silenciarla mientras se capta.
- Solo hay un micrófono virtual.
- Al instalar VB-CABLE, Windows puede ponerlo como salida o micrófono predeterminado. Rill lo detecta y lo corrige con un clic.
- Rill no se conecta a internet ni recoge datos. Guarda sus ajustes en `%APPDATA%\Rill`.

## Si usas Mac

Rill es la versión reducida para Windows de [Auvra](https://auvra.jetstreamlabs.app/es/), una aplicación de dispositivos de audio virtuales para macOS, también de Jetstream Labs. Auvra hace mucho más: varios dispositivos virtuales, efectos en cada fuente, enrutamiento de canales, grabación, escenas y automatización. La versión gratuita no tiene límite de tiempo y permite dos dispositivos con dos fuentes cada uno. La versión completa se compra una sola vez. Requiere macOS 14.4 o posterior.

## Compilación

Necesitas el SDK de .NET 10.

```bash
dotnet test tests/Rill.Core.Tests -c Release
dotnet test tests/Rill.App.Tests -c Release
dotnet publish src/Rill.App -c Release -r win-x64 --self-contained -o artifacts/app
```

`src/Rill.Core` contiene el motor de mezcla y no depende de Windows. `src/Rill.Windows` se encarga del audio de Windows (WASAPI). `src/Rill.App` es la interfaz, hecha con Avalonia. El instalador lo genera el flujo Build con Inno Setup; ese flujo se inicia a mano.

## Licencia

Copyright 2026 Jetstream Labs. Rill se publica bajo la [Apache License 2.0](LICENSE). El software de terceros que incluye figura en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). VB-CABLE es un programa aparte de VB-Audio, con sus propias condiciones.
