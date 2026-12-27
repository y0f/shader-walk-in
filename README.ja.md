<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">3D シェーダーを貼り付けて、VRChat でその中を歩き回れます。<br><a href="https://y0f.github.io/shader-walk-in/">ブラウザーで試す</a></p>

<p align="center">
  <a href="README.md">English</a> | 日本語 | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <img src=".github/vrchat.png" width="960" alt="VRChat の画面：周りに広がる柱の広間、洞窟が見える窓、手に持った島">
</p>

Shadertoy などの 3D シェーダーのコードを Unity のウィンドウに貼り付け、ワールドでの見せ方を選びます。

- **Whole world（ワールド全体）：** シェーダーが周り全体に広がり、その中を歩けます。
- **Window（窓）：** 自分のワールドに置いた枠の向こうに、シェーダーの世界が見えます。部屋からの眺めや、ギャラリーの絵などに使えます。
- **Model in a box（箱の中の模型）：** シェーダーのカメラが見ているものを、机に置いたり手に持ったりできる物として表示します。

コードの中の数値や色は、パネルのスライダーになります。ワールドにいる全員が同じシェーダーの同じ瞬間を見て、画質は一人ひとりの動作速度に合わせて自動で調整されます。

## インストール

VRChat SDK 3.10（3.10.7 以降）のワールドプロジェクトが必要です。

1. VRChat Creator Companion の `Settings > Packages > Add Repository` で、次のリストを追加します。
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. そこでプロジェクトを開き、**shader walk-in** を追加します。または[最新リリース](https://github.com/y0f/shader-walk-in/releases)の zip を `Packages/io.github.y0f.shader-walk-in` に展開します。
3. Unity で `Tools > Shader walk-in > Make a demo scene` を選びます。シェーダーを貼り付けるときは `Open` です。

カメラ、テクスチャ、速度、プリセット、Udon からの操作は[ガイド](docs/usage.md)（英語）で説明しています。

## 仕組み

GLSL を読み取ってカメラのレイを見つけ、左右それぞれのプレイヤーの目に置き換えます。シェーダーがレイ上で最後に調べた距離が深度になるので、プレイヤーや物が前にも後ろにも正しく立てます。結果は Unity 用の HLSL シェーダーとして書き出されます。

一度も試していなかった 234 個のシェーダーのうち、230 個は変換後も同じ画像になりました。コードを読む前に選んだ 20 個では、14 個でカメラが見つかりました。見つからないときは手動で設定できます。すべての測定は[結果](RESULTS.md)（英語）にあります。

VRChat でのテストには、Keith Bradner さんの仮想 SteamVR ヘッドセット [driver_asvr](https://github.com/keithbradner/driver_asvr) を使いました。

## 制限

- 平面の 2D シェーダーは、入れる空間がないため変換を断ります。
- 自分自身の直前の画像を混ぜるシェーダー（パストレーサーなど）は、その画像なしで描画され、正しく見えないことが多いです。
- サウンド、動画、マウス、キーボードの入力は機能しません。
- 重いシェーダーは重いままです。ウィンドウで速度を測ることができ、アップロード前に警告も出ます。

## ロードマップ

- [x] カメラ、深度、HLSL への変換
- [x] テクスチャと複数パスのシェーダー
- [x] ワールド全体、窓、箱の中の模型
- [x] 設定パネル、プリセット、Udon からの操作
- [x] 全員が同じシェーダー、設定、時間
- [x] ミラーと VRChat カメラ
- [x] ブラウザー版

## ライセンス

[MPL-2.0](LICENSE)。対象はこのツールで、貼り付けるシェーダーは含みません。シェーダーには作者のライセンスがそのまま適用されます。Shadertoy の標準ライセンスは商用利用を認めていません。変換ツール自体の開発については[こちら](docs/development.md)（英語）をご覧ください。

<p align="center">制作： <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
