<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">Pega un shader 3D y paséate por dentro en VRChat.<br><a href="https://y0f.github.io/shader-walk-in/">Pruébalo en el navegador</a></p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | Español
</p>

<p align="center">
  <img src=".github/vrchat.png" width="960" alt="En VRChat: una sala de columnas a tu alrededor, una ventana a una cueva y una isla sostenida en la mano">
</p>

Pega el código de un shader 3D, por ejemplo de Shadertoy, en una ventana de Unity y elige cómo se muestra en tu mundo:

- **Whole world (todo el mundo):** el shader te rodea por completo y te paseas por él.
- **Window (ventana):** un marco en tu propio mundo con el mundo del shader detrás, como la vista desde una habitación o un cuadro en una galería.
- **Model in a box (maqueta en una caja):** lo que mira la cámara del shader, como un objeto sobre una mesa o en la mano de alguien.

Los números y colores del código pasan a ser controles deslizantes en un panel. Todos los que están en el mundo ven el mismo shader en el mismo momento, y la calidad se ajusta sola a la velocidad de cada visitante.

## Instalación

Necesitas un proyecto de mundo con el SDK de VRChat 3.10.7 o una versión 3.10 posterior.

1. En el VRChat Creator Companion, añade esta lista en `Settings > Packages > Add Repository`:
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. Abre ahí tu proyecto y añade **shader walk-in**. También puedes descomprimir el zip de la [última versión](https://github.com/y0f/shader-walk-in/releases) en `Packages/io.github.y0f.shader-walk-in`.
3. En Unity, elige `Tools > Shader walk-in > Make a demo scene`, u `Open` para pegar un shader.

La [guía](docs/usage.md) (en inglés) explica la cámara, las texturas, la velocidad, los preajustes y el uso desde Udon.

## Cómo funciona

Lee el GLSL, encuentra el rayo de la cámara y pone en su lugar los ojos del jugador, cada uno por separado. La última distancia del rayo que consultó el shader se convierte en la profundidad, así que los jugadores y los objetos pueden estar delante o detrás de las cosas. El resultado se guarda como un shader HLSL para Unity.

De 234 shaders nunca usados antes, 230 dan la misma imagen después de la conversión. De 20 elegidos antes de leer su código, se encontró la cámara en 14. Si no se encuentra, puedes colocarla a mano. Todas las mediciones están en los [resultados](RESULTS.md) (en inglés).

Probado en VRChat con [driver_asvr](https://github.com/keithbradner/driver_asvr), un visor virtual para SteamVR de Keith Bradner.

## Límites

- Los shaders planos en 2D se rechazan: no hay nada en lo que entrar.
- Los shaders que mezclan su propia imagen anterior, como los path tracers, se dibujan sin ella y a menudo se ven mal.
- Las entradas de sonido, vídeo, ratón y teclado no hacen nada.
- Un shader pesado sigue siendo pesado. La ventana lo mide y te avisa antes de subir el mundo.

## Hoja de ruta

- [x] Cámara, profundidad y conversión a HLSL
- [x] Texturas y shaders con varias pasadas
- [x] Todo el mundo, ventana y maqueta en una caja
- [x] Panel de ajustes, preajustes y control desde Udon
- [x] El mismo shader, los mismos ajustes y el mismo tiempo para todos
- [x] Espejos y la cámara de VRChat
- [x] Versión para el navegador

## Licencia

[MPL-2.0](LICENSE). Cubre la herramienta, no los shaders que pegues. Esos conservan la licencia de su autor, y la licencia por defecto de Shadertoy no permite el uso comercial. Para trabajar en el conversor, consulta [desarrollo](docs/development.md) (en inglés).

<p align="center">Hecho por <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
