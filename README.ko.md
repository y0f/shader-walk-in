<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">3D 셰이더를 붙여넣고 VRChat에서 그 안을 걸어 다니세요.<br><br><a href="https://y0f.github.io/shader-walk-in/">브라우저에서 해 보기</a></p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | 한국어 | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#설치">설치</a> · <a href="docs/usage.md">사용법(영어)</a> · <a href="#작동-방식">작동 방식</a> · <a href="#결과">결과</a> · <a href="#로드맵">로드맵</a>
</p>

<p align="center">
  <img src=".github/window.png" width="800" alt="Unity 창: 왼쪽은 코드와 설정, 오른쪽은 셰이더">
</p>

Shadertoy 등에서 가져온 3D 셰이더를 Unity 창에 붙여넣으면, VR에서 다른 사람들과 함께 걸어 다닐 수 있는 공간이 됩니다. 코드 안의 숫자와 색은 슬라이더가 됩니다.

## 설치

VRChat SDK 3.10(3.10.7 이상)을 쓰는 월드 프로젝트가 필요합니다.

1. VRChat Creator Companion의 `Settings > Packages > Add Repository`에서 다음 목록을 추가하세요.
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. 거기서 프로젝트를 열고 **shader walk-in**을 추가하세요. 또는 [최신 릴리스](https://github.com/y0f/shader-walk-in/releases)의 zip을 `Packages/io.github.y0f.shader-walk-in`에 풀어도 됩니다.
3. Unity에서 `Tools > Shader walk-in > Make a demo scene`을 고르세요. 셰이더를 붙여넣으려면 `Open`을 고르세요.

카메라, 설정, 텍스처, 속도, Udon에서 쓰는 방법은 [안내서](docs/usage.md)(영어)에 있습니다.

## 작동 방식

1. C#으로 작성한 파서가 GLSL을 읽고 모든 식의 타입을 알아냅니다.
2. 방향이 픽셀마다 달라지는 첫 번째 `origin + direction * distance`를 찾습니다. 이것이 카메라 광선입니다.
3. 시작점과 방향을 셰이더 자체의 카메라 계산이 끝나는 곳까지 거슬러 올라가, 광선을 기록하거나 바꾸는 호출을 그 자리에 넣습니다.
4. 셰이더가 광선에서 마지막으로 확인한 거리를 기록합니다. 이것이 깊이가 되어, 다른 플레이어가 물체의 앞이나 뒤에 올바르게 설 수 있습니다.
5. 셰이더를 HLSL로 변환합니다.

## 결과

| 시험 | 결과 |
|---|---|
| 카메라 찾기, 코드를 읽기 전에 고른 셰이더 20개 | 14개 작동, 그중 11개는 깊이도 정확 |
| HLSL 변환, 한 번도 돌려 보지 않은 셰이더 234개 | 230개가 원본과 일치 |
| 텍스처를 쓰는 셰이더 변환, 한 번도 돌려 보지 않은 73개 | 73개가 원본과 일치 |
| Unity, 카메라를 찾은 개발용 셰이더 26개 | 24개가 원본과 일치, 양쪽 눈의 그림과 깊이도 정확 |
| Unity, 여러 패스를 쓰는 셰이더 11개(자신의 직전 그림을 섞는 것은 제외) | 9개가 원본과 일치 |

두 눈의 위치는 에디터에서 직접 설정했습니다. 월드, 패널, 저장은 VRChat 시뮬레이터에서 플레이어 한 명으로 시험했습니다. 실패한 것까지 포함한 자세한 내용은 [결과](RESULTS.md)(영어)에 있습니다.

## 안 되는 것

- 평면 2D 셰이더는 입체가 되지 않습니다. 메시지를 표시하고 변환을 거부합니다.
- 자신의 직전 그림을 섞는 셰이더(패스 트레이서 등)는 그 그림 없이 그려집니다. 제대로 보이지 않는 경우가 많고, 시험한 8개 중 2개만 원본과 일치합니다.
- 사운드, 동영상, 마우스, 키보드는 작동하지 않습니다.
- 모든 셰이더에서 카메라를 찾지는 못합니다. 직접 설정할 수 있지만, 벡터가 아니라 개별 숫자로 광선을 진행하는 셰이더는 안 됩니다.
- 무거운 셰이더는 여전히 무겁습니다. 월드를 만들기 전에 창에서 속도를 재 보세요.

## 로드맵

만들고 시험까지 마친 항목에만 체크합니다.

- [x] **카메라**
  - [x] 타입을 알아내고 오류가 난 줄을 알려 주는 GLSL 파서
  - [x] 카메라 광선을 찾아 다른 광선으로 바꾸기
  - [x] 셰이더 자체 카메라의 위치, 방향, 시야각 읽기
  - [x] 광선을 따라 잰 깊이
  - [x] 평면 셰이더 거부
  - [x] 코드를 보지 않고 고른 셰이더 20개로 시험: 14개 작동, 그중 11개는 깊이도 정확
  - [x] 카메라를 찾지 못했을 때 직접 설정하기
  - [x] 수평 맞추기, 그리고 움직이는 카메라에서 함께 이동할지 제자리에 설지 선택하기
  - [x] 비네트처럼 화면에 고정된 효과를 VR에서 빼기
- [x] **HLSL 변환**
  - [x] 언어 기능 시험 22개: 행렬, 구조체, 배열, 매크로, 반복문
  - [x] 한 번도 돌려 보지 않은 셰이더 234개로 시험: 230개가 원본과 일치
  - [x] 모든 결과에 원본과의 일치 점수 표시
  - [x] 텍스처, 3D 텍스처, 큐브맵
  - [x] 텍스처를 쓰는, 한 번도 돌려 보지 않은 셰이더 73개로 시험: 73개가 원본과 일치
  - [x] 여러 패스를 쓰는 셰이더: 11개 중 9개가 원본과 일치
  - [ ] 자신의 직전 그림을 섞는 셰이더
- [ ] **Unity에서의 VR**
  - [x] PC에서 양쪽 눈: Unity의 두 가지 싱글 패스 방식 모두
  - [x] 깊이 버퍼: 플레이어와 물체가 앞이나 뒤에 올바르게 보이기
  - [x] 거울
  - [ ] Quest 단독 실행에서 양쪽 눈
  - [ ] VRChat 카메라
- [x] **설정**
  - [x] 셰이더 자체의 숫자, 색, 스위치를 슬라이더, 색상 선택기, 체크박스로 만들기
  - [x] 월드 크기, 시작 위치, 시간 속도, 카메라 움직임
  - [x] PC와 Quest별 품질: 해상도, 스텝 수, 시야 거리
  - [x] 선택한 프레임 속도에 맞추는 자동 품질
  - [x] 월드 안의 설정 패널, 방문자별로 저장
  - [x] Udon으로 제어, 프리셋
- [ ] **Unity 도구**
  - [x] 셰이더를 붙여넣는 창, 실시간 미리보기
  - [x] 너무 무거운 셰이더는 업로드 전에 경고
  - [x] 셰이더 사이의 페이드
  - [x] 셰이더마다 원작자와 라이선스 남기기
  - [ ] 모두에게 같은 시간, 셰이더, 설정
- [ ] **1.0**
  - [x] VRChat Creator Companion용 목록
  - [x] 문서와 데모 씬
- [x] **웹 버전**
  - [x] 브라우저에서 셰이더를 붙여 넣고 걸어 다니기, 링크로 공유하기
  - [ ] VR 헤드셋

## 변환기 개발

.NET 9 SDK가 필요합니다. `.glsl` 파일을 `corpus/my-shaders`에 넣으세요.

```sh
sh run.sh my-shaders    # 바뀐 셰이더를 out/my-shaders에 저장합니다
dotnet src/Cli/bin/Release/net9.0/walkin.dll hlsl corpus/my-shaders out/my-shaders-hlsl    # 셰이더를 HLSL로 변환합니다
```

그림과 측정은 `prototype/render.mjs`가 담당합니다. Node.js와, 현재로서는 Windows에 설치된 특정 버전의 Playwright 헤드리스 Chromium이 필요합니다. 시험용 셰이더는 포함되어 있지 않습니다. `prototype/select.py`가 [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset)의 파일에서 고릅니다.

## 라이선스

[MPL-2.0](LICENSE). 이 도구에만 적용되며, 붙여넣는 셰이더에는 적용되지 않습니다. 셰이더에는 원작자의 라이선스가 그대로 적용되고, Shadertoy의 기본 라이선스는 상업적 이용을 허용하지 않습니다.

<p align="center">제작: <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
