<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">Pega un shader 3D y paséate por dentro en VRChat.<br><br><a href="https://y0f.github.io/shader-walk-in/">Pruébalo en el navegador</a></p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | Español
</p>

<p align="center">
  <a href="#instalación">Instalación</a> · <a href="docs/usage.md">Cómo se usa (en inglés)</a> · <a href="#cómo-funciona">Cómo funciona</a> · <a href="#resultados">Resultados</a> · <a href="#hoja-de-ruta">Hoja de ruta</a>
</p>

<p align="center">
  <img src=".github/window.png" width="800" alt="La ventana en Unity: a la izquierda el código y los ajustes, a la derecha el shader">
</p>

Pegas un shader 3D, por ejemplo de Shadertoy, en una ventana de Unity. Se convierte en un lugar por el que te paseas en VR junto con otras personas. Los números y colores del código pasan a ser controles deslizantes.

## Instalación

Necesitas un proyecto de mundo con el SDK de VRChat 3.10.7 o una versión 3.10 posterior.

1. Añade esta lista al VRChat Creator Companion, en `Settings > Packages > Add Repository`:
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. Abre ahí tu proyecto y añade **shader walk-in**. También puedes descomprimir el zip de la [última versión](https://github.com/y0f/shader-walk-in/releases) en `Packages/io.github.y0f.shader-walk-in`.
3. En Unity, elige `Tools > Shader walk-in > Make a demo scene`, u `Open` para pegar un shader.

La [guía](docs/usage.md) (en inglés) explica el resto: cámara, ajustes, texturas, velocidad y uso desde Udon.

## Cómo funciona

1. Un analizador escrito en C# lee el GLSL y deduce el tipo de cada expresión.
2. Busca el primer `origin + direction * distance` cuya dirección cambia en cada píxel. Ese es el rayo de la cámara.
3. Sigue el origen y la dirección hasta donde termina la cámara del propio shader, y pone ahí una llamada que registra o sustituye el rayo.
4. Registra la última distancia del rayo que consultó el shader. Eso da la profundidad, para que otros jugadores puedan estar delante o detrás de las cosas.
5. Convierte el shader a HLSL.

## Resultados

| Prueba | Resultado |
|---|---|
| Encontrar la cámara, 20 shaders elegidos antes de leer su código | 14 funcionan, 11 de ellos también con profundidad |
| Conversión a HLSL, 234 shaders nunca usados antes | 230 coinciden con el original |
| Conversión con texturas, 73 shaders nunca usados antes | 73 coinciden con el original |
| En Unity, 26 shaders de desarrollo con cámara | 24 coinciden con el original, con la imagen y la profundidad correctas para cada ojo |
| En Unity, 11 shaders con varias pasadas, sin los que mezclan su propia imagen anterior | 9 coinciden con el original |

Los dos ojos se colocaron a mano en el editor. El mundo, el panel y el guardado se probaron en el simulador de VRChat con un solo jugador. Todos los detalles, también de lo que falla, están en los [resultados](RESULTS.md) (en inglés).

## Qué no funciona

- Los shaders planos en 2D siguen siendo planos. Se rechazan con un mensaje.
- Los shaders que mezclan su propia imagen anterior, como los path tracers, se dibujan sin ella. A menudo se ven mal: de 8 probados, 2 coinciden con el original.
- El sonido, el vídeo, el ratón y el teclado no hacen nada.
- La cámara no se encuentra en todos los shaders. Puedes colocarla a mano, salvo si el shader avanza con números sueltos en lugar de vectores.
- Un shader pesado sigue siendo pesado. Mídelo en la ventana antes de construir un mundo a su alrededor.

## Hoja de ruta

Una casilla se marca cuando está hecha y probada.

- [x] **Cámara**
  - [x] Analizador de GLSL con tipos y errores que indican la línea
  - [x] Encontrar el rayo de la cámara y poner otro en su lugar
  - [x] Leer la posición, la dirección y el campo de visión de la cámara del propio shader
  - [x] Profundidad a lo largo del rayo
  - [x] Rechazar los shaders planos
  - [x] Prueba con 20 shaders elegidos sin ver su código: 14 funcionan, 11 con profundidad
  - [x] Colocar la cámara a mano cuando no se encuentra
  - [x] Horizonte nivelado y, con cámaras en movimiento, elegir entre ir con ellas o quedarse quieto
  - [x] Dejar fuera de la VR los efectos fijos a la pantalla, como el viñeteado
- [x] **Conversión a HLSL**
  - [x] 22 pruebas del lenguaje: matrices, structs, arrays, macros, bucles
  - [x] Prueba con 234 shaders nunca usados antes: 230 coinciden con el original
  - [x] Una puntuación de parecido con el original para cada resultado
  - [x] Texturas, texturas 3D y cubemaps
  - [x] Prueba con 73 shaders con texturas nunca usados antes: 73 coinciden con el original
  - [x] Shaders con varias pasadas: 9 de 11 coinciden con el original
  - [ ] Shaders que mezclan su propia imagen anterior
- [ ] **VR en Unity**
  - [x] Los dos ojos, en los dos modos de una sola pasada de Unity en PC
  - [x] Búfer de profundidad, para que jugadores y objetos puedan estar delante y detrás de las cosas
  - [x] Espejos
  - [ ] Los dos ojos en un Quest autónomo
  - [ ] La cámara de VRChat
- [x] **Ajustes**
  - [x] Los números, colores e interruptores del propio shader como controles deslizantes, selectores de color y casillas
  - [x] Tamaño del mundo, posición inicial, velocidad del tiempo y movimiento de la cámara
  - [x] Calidad para PC y Quest: resolución, pasos, distancia de visión
  - [x] Calidad automática para los fps elegidos
  - [x] Panel de ajustes en el mundo, guardado por visitante
  - [x] Control desde Udon, preajustes
- [ ] **Herramienta de Unity**
  - [x] Ventana para pegar un shader, con vista previa en vivo
  - [x] Aviso antes de subir el mundo cuando un shader es demasiado pesado
  - [x] Fundido entre shaders
  - [x] Autor y licencia guardados con cada shader
  - [ ] El mismo tiempo, shader y ajustes para todos
- [ ] **1.0**
  - [x] Lista para el VRChat Creator Companion
  - [x] Documentación y una escena de demostración
- [x] **Versión web**
  - [x] Pegar un shader y caminar por él en el navegador, compartirlo con un enlace
  - [ ] En un visor

## Trabajar en el conversor

Necesitas el SDK de .NET 9. Pon archivos `.glsl` en `corpus/my-shaders`:

```sh
sh run.sh my-shaders    # guarda los shaders modificados en out/my-shaders
dotnet src/Cli/bin/Release/net9.0/walkin.dll hlsl corpus/my-shaders out/my-shaders-hlsl    # convierte los shaders a HLSL
```

Las imágenes y las mediciones salen de `prototype/render.mjs`. Necesita Node.js y, por ahora, una versión concreta del Chromium sin interfaz de Playwright en Windows. Los shaders de prueba no están incluidos: `prototype/select.py` los elige de los archivos de [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset).

## Licencia

[MPL-2.0](LICENSE). Cubre la herramienta, no los shaders que pegues. Esos conservan la licencia de su autor, y la licencia por defecto de Shadertoy no permite el uso comercial.

<p align="center">Hecho por <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
