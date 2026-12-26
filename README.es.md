<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">Pega un shader 3D y paséate por dentro en VRChat.<br>Un primer prototipo: el cambio de cámara funciona, la herramienta para Unity todavía no existe.</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | Español
</p>

<p align="center">
  <a href="#cómo-funciona">Cómo funciona</a> · <a href="#resultados">Resultados</a> · <a href="#hoja-de-ruta">Hoja de ruta</a> · <a href="#pruébalo">Pruébalo</a>
</p>

## Qué hará

Pegas un shader 3D, por ejemplo de Shadertoy, en una ventana de Unity. La herramienta lo convierte en un lugar por el que te paseas en VR junto con otras personas.

**Todavía no hay paquete para Unity.** Lo que funciona por ahora es encontrar y sustituir la cámara dentro de un shader, y convertir shaders a HLSL, el lenguaje que usa Unity.

## Cómo funciona

1. Un analizador escrito en C# lee el GLSL y deduce el tipo de cada expresión.
2. Busca el primer `origin + direction * distance` cuya dirección cambia en cada píxel. Ese es el rayo de la cámara.
3. Sigue el origen y la dirección hasta donde termina la cámara del propio shader, y pone ahí una llamada que registra o sustituye el rayo.
4. Registra la última distancia del rayo que consultó el shader. Eso da la profundidad, para que más adelante otros jugadores puedan estar delante o detrás de las cosas.
5. Convierte el shader a HLSL.

## Resultados

Probado con 20 shaders de licencia abierta, elegidos antes de leer su código: **el cambio de cámara funcionó en 14, y 11 de ellos también tenían la profundidad correcta.** Otros dos funcionan tras correcciones posteriores. Todos los detalles, también de lo que falla, están en los [resultados](RESULTS.md) (en inglés).

**Conversión a HLSL:** 230 de 234 shaders con los que nunca se había ejecutado coinciden con la imagen original. Tres necesitan texturas y uno se queda justo por debajo.

La prueba dibuja con el procesador. **En Unity**, 24 de los 26 shaders de desarrollo con cámara coinciden con el original, con la imagen y la profundidad correctas para cada ojo.

## Qué no funciona

- Los shaders planos en 2D siguen siendo planos. Se rechazan con un mensaje.
- Todavía no se admiten shaders con varias pasadas, texturas o sonido.
- No se reconocen los shaders que avanzan con números sueltos en lugar de vectores.

## Hoja de ruta

Una casilla se marca cuando está hecha y probada.

- [ ] **Cámara**
  - [x] Analizador de GLSL con tipos y errores que indican la línea
  - [x] Encontrar el rayo de la cámara y poner otro en su lugar
  - [x] Leer la posición, la dirección y el campo de visión de la cámara del propio shader
  - [x] Profundidad a lo largo del rayo
  - [x] Rechazar los shaders planos
  - [x] Prueba con 20 shaders elegidos sin ver su código: 14 funcionan, 11 con profundidad
  - [ ] Colocar la cámara a mano cuando no se encuentra
  - [ ] Horizonte nivelado y, con cámaras en movimiento, elegir entre ir con ellas o quedarse quieto
  - [ ] Dejar fuera de la VR los efectos fijos a la pantalla, como el viñeteado
- [ ] **Conversión a HLSL**
  - [x] 22 pruebas del lenguaje: matrices, structs, arrays, macros, bucles
  - [x] Prueba con 234 shaders nunca usados antes: 230 coinciden con el original
  - [x] Una puntuación de parecido con el original para cada resultado
  - [ ] Texturas y cubemaps
- [ ] **VR en Unity**
  - [ ] Los dos ojos, en los dos modos de una sola pasada de Unity en PC y en multiview en un Quest autónomo
  - [x] Búfer de profundidad, para que jugadores y objetos puedan estar delante y detrás de las cosas
  - [ ] Espejos y la cámara de VRChat
- [ ] **Ajustes**
  - [ ] Los números, colores e interruptores del propio shader como controles deslizantes, selectores de color y casillas
  - [ ] Tamaño del mundo, posición inicial, velocidad del tiempo y movimiento de la cámara
  - [ ] Calidad por dispositivo: resolución, pasos, distancia de visión, antialiasing
  - [ ] Calidad automática para los fps elegidos
  - [ ] Panel de ajustes en el mundo, guardado por visitante
  - [ ] Control desde Udon y animaciones, preajustes
- [ ] **Herramienta de Unity**
  - [ ] Ventana para pegar un shader, con vista previa en vivo
  - [ ] Aviso antes de subir el mundo cuando un shader es demasiado pesado
  - [ ] Tiempo sincronizado y transformación entre shaders
  - [ ] Autor y licencia guardados con cada shader
- [ ] **1.0:** instalación desde el VRChat Creator Companion, documentación
- [ ] **Después de la 1.0:** shaders con varias pasadas, una versión web

## Pruébalo

Necesitas el SDK de .NET 9. Pon archivos `.glsl` en `corpus/my-shaders`:

```sh
sh run.sh my-shaders    # guarda los shaders modificados en out/my-shaders
dotnet src/Cli/bin/Release/net9.0/walkin.dll hlsl corpus/my-shaders out/my-shaders-hlsl    # convierte los shaders a HLSL
```

Las imágenes y las mediciones salen de `prototype/render.mjs`. Necesita Node.js y, por ahora, una versión concreta del Chromium sin interfaz de Playwright en Windows. Los shaders de prueba no están incluidos: `prototype/select.py` los elige de los archivos de [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset).

## Licencia

[MPL-2.0](LICENSE). Cubre la herramienta, no los shaders que pegues. Esos conservan la licencia de su autor, y la licencia por defecto de Shadertoy no permite el uso comercial.

<p align="center">Hecho por <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
