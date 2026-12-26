<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">3D 셰이더를 붙여넣고 VRChat에서 그 안을 걸어 다니세요.<br>초기 시제품입니다. 카메라 교체는 작동하지만 Unity 도구는 아직 없습니다.</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | 한국어 | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#작동-방식">작동 방식</a> · <a href="#결과">결과</a> · <a href="#사용해-보기">사용해 보기</a>
</p>

## 목표

Shadertoy 등에서 가져온 3D 셰이더를 Unity 창에 붙여넣으면, VR에서 다른 사람들과 함께 걸어 다닐 수 있는 공간으로 바뀝니다.

**Unity 패키지는 아직 없습니다.** 지금 있는 것은 가장 어려운 부분, 즉 셰이더 안의 카메라를 찾아 내 머리로 바꾸는 기능입니다.

## 작동 방식

1. C#으로 작성한 파서가 GLSL을 읽고 모든 식의 타입을 알아냅니다.
2. 방향이 픽셀마다 달라지는 첫 번째 `origin + direction * distance`를 찾습니다. 이것이 카메라 광선입니다.
3. 시작점과 방향을 셰이더 자체의 카메라 계산이 끝나는 곳까지 거슬러 올라가, 광선을 기록하거나 바꾸는 호출을 그 자리에 넣습니다.
4. 셰이더가 광선에서 마지막으로 확인한 거리를 기록합니다. 이것이 깊이가 되어, 나중에 다른 플레이어가 물체의 앞이나 뒤에 올바르게 설 수 있습니다.

## 결과

코드를 읽기 전에 고른 공개 라이선스 셰이더 20개로 시험했습니다. **카메라 교체는 14개에서 작동했고, 그중 11개는 깊이도 정확했습니다.** 이후 수정으로 2개가 더 작동합니다. 실패한 것까지 포함한 자세한 내용은 [결과](RESULTS.md)(영어)에 있습니다.

시험 화면은 CPU로 그렸습니다.

## 안 되는 것

- 평면 2D 셰이더는 입체가 되지 않습니다. 메시지를 표시하고 변환을 거부합니다.
- 여러 패스, 텍스처, 사운드를 쓰는 셰이더는 아직 지원하지 않습니다.
- 벡터가 아니라 개별 숫자로 광선을 진행하는 셰이더는 인식하지 못합니다.

## 사용해 보기

.NET 9 SDK가 필요합니다. `.glsl` 파일을 `corpus/my-shaders`에 넣으세요.

```sh
sh run.sh my-shaders    # 바뀐 셰이더를 out/my-shaders에 저장합니다
```

그림과 측정은 `prototype/render.mjs`가 담당합니다. Node.js와, 현재로서는 Windows에 설치된 특정 버전의 Playwright 헤드리스 Chromium이 필요합니다. 시험용 셰이더는 포함되어 있지 않습니다. `prototype/select.py`가 [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset)의 파일에서 고릅니다.

## 라이선스

[MPL-2.0](LICENSE). 이 도구에만 적용되며, 붙여넣는 셰이더에는 적용되지 않습니다. 셰이더에는 원작자의 라이선스가 그대로 적용되고, Shadertoy의 기본 라이선스는 상업적 이용을 허용하지 않습니다.

<p align="center">제작: <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
