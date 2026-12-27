<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">3D 셰이더를 붙여넣고 VRChat에서 그 안을 걸어 다니세요.<br><a href="https://y0f.github.io/shader-walk-in/">브라우저에서 해 보기</a></p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | 한국어 | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <img src=".github/vrchat.png" width="960" alt="VRChat 화면: 주위를 둘러싼 기둥의 홀, 동굴이 보이는 창, 손에 든 섬">
</p>

Shadertoy 등에서 가져온 3D 셰이더 코드를 Unity 창에 붙여넣고, 월드에서 어떻게 보여 줄지 고르세요.

- **Whole world(월드 전체):** 셰이더가 주위 전체에 펼쳐지고, 그 안을 걸어 다닙니다.
- **Window(창):** 내 월드에 놓은 틀 너머로 셰이더의 세계가 보입니다. 방에서 보는 풍경이나 갤러리의 그림으로 쓸 수 있습니다.
- **Model in a box(상자 속 모형):** 셰이더의 카메라가 보고 있는 것을 탁자에 올려놓거나 손에 들 수 있는 물체로 보여 줍니다.

코드 안의 숫자와 색은 패널의 슬라이더가 됩니다. 월드에 있는 모두가 같은 셰이더의 같은 순간을 보고, 화질은 방문자마다 속도에 맞춰 자동으로 조절됩니다.

## 설치

VRChat SDK 3.10(3.10.7 이상)을 쓰는 월드 프로젝트가 필요합니다.

1. VRChat Creator Companion의 `Settings > Packages > Add Repository`에서 다음 목록을 추가하세요.
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. 거기서 프로젝트를 열고 **shader walk-in**을 추가하세요. 또는 [최신 릴리스](https://github.com/y0f/shader-walk-in/releases)의 zip을 `Packages/io.github.y0f.shader-walk-in`에 풀어도 됩니다.
3. Unity에서 `Tools > Shader walk-in > Make a demo scene`을 고르세요. 셰이더를 붙여넣으려면 `Open`을 고르세요.

카메라, 텍스처, 속도, 프리셋, Udon에서 쓰는 방법은 [안내서](docs/usage.md)(영어)에 있습니다.

## 작동 방식

GLSL을 읽어 카메라 광선을 찾고, 그 자리에 플레이어의 두 눈을 각각 넣습니다. 셰이더가 광선에서 마지막으로 확인한 거리가 깊이가 되어, 플레이어와 물체가 앞이나 뒤에 올바르게 설 수 있습니다. 결과는 Unity용 HLSL 셰이더로 저장됩니다.

한 번도 돌려 보지 않은 셰이더 234개 중 230개가 변환 후에도 같은 그림이 됩니다. 코드를 읽기 전에 고른 20개 중에서는 14개에서 카메라를 찾았습니다. 찾지 못하면 직접 설정할 수 있습니다. 모든 측정은 [결과](RESULTS.md)(영어)에 있습니다.

VRChat 시험에는 Keith Bradner의 가상 SteamVR 헤드셋 [driver_asvr](https://github.com/keithbradner/driver_asvr)을 사용했습니다.

## 한계

- 평면 2D 셰이더는 들어갈 공간이 없으므로 변환을 거부합니다.
- 자신의 직전 그림을 섞는 셰이더(패스 트레이서 등)는 그 그림 없이 그려지며, 제대로 보이지 않는 경우가 많습니다.
- 사운드, 동영상, 마우스, 키보드 입력은 작동하지 않습니다.
- 무거운 셰이더는 여전히 무겁습니다. 창에서 속도를 잴 수 있고, 업로드 전에 경고가 나옵니다.

## 로드맵

- [x] 카메라, 깊이, HLSL 변환
- [x] 텍스처와 여러 패스를 쓰는 셰이더
- [x] 월드 전체, 창, 상자 속 모형
- [x] 설정 패널, 프리셋, Udon에서 제어
- [x] 모두에게 같은 셰이더, 설정, 시간
- [x] 거울과 VRChat 카메라
- [x] 브라우저 버전

## 라이선스

[MPL-2.0](LICENSE). 이 도구에만 적용되며, 붙여넣는 셰이더에는 적용되지 않습니다. 셰이더에는 원작자의 라이선스가 그대로 적용되고, Shadertoy의 기본 라이선스는 상업적 이용을 허용하지 않습니다. 변환기 자체를 개발하려면 [개발 문서](docs/development.md)(영어)를 보세요.

<p align="center">제작: <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
