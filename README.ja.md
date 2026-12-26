<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">3D シェーダーを貼り付けて、VRChat でその中を歩き回る。<br>初期の試作版です。カメラの置き換えは動きますが、Unity 用のツールはまだありません。</p>

<p align="center">
  <a href="README.md">English</a> | 日本語 | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#仕組み">仕組み</a> · <a href="#結果">結果</a> · <a href="#試してみる">試してみる</a>
</p>

## 目指すもの

Shadertoy などの 3D シェーダーを Unity のウィンドウに貼り付けると、VR でほかの人と一緒に歩き回れる場所に変わります。

**Unity パッケージはまだありません。** 今あるのは一番難しい部分、つまりシェーダーの中のカメラを見つけて、自分の頭に置き換える仕組みです。

## 仕組み

1. C# で書いたパーサーが GLSL を読み、すべての式の型を調べます。
2. 方向がピクセルごとに変わる最初の `origin + direction * distance` を探します。これがカメラのレイです。
3. 始点と方向を、シェーダー自身のカメラの処理が終わる場所までさかのぼり、レイを記録または置き換える呼び出しをそこに入れます。
4. シェーダーがレイ上で最後に調べた距離を記録します。これが深度になり、将来ほかのプレイヤーが物の前や後ろに正しく立てるようになります。

## 結果

コードを読む前に選んだ、オープンなライセンスのシェーダー 20 個で試しました。**カメラの置き換えは 14 個で動き、そのうち 11 個は深度も正しく出ました。** その後の修正で、さらに 2 個が動くようになりました。失敗したものも含めた詳細は[結果](RESULTS.md)（英語）にあります。

テストの描画は CPU で行っています。

## できないこと

- 平面の 2D シェーダーは立体になりません。メッセージを出して変換を断ります。
- 複数パス、テクスチャ、サウンドを使うシェーダーにはまだ対応していません。
- ベクトルではなく個別の数値でレイを進めるシェーダーは認識できません。

## 試してみる

.NET 9 SDK が必要です。`.glsl` ファイルを `corpus/my-shaders` に入れてください。

```sh
sh run.sh my-shaders    # 置き換えたシェーダーを out/my-shaders に書き出します
```

画像と測定には `prototype/render.mjs` を使います。Node.js と、今のところ Windows 上の特定バージョンの Playwright ヘッドレス Chromium が必要です。テスト用のシェーダーは含まれていません。`prototype/select.py` が [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset) のファイルから選びます。

## ライセンス

[MPL-2.0](LICENSE)。対象はこのツールで、貼り付けるシェーダーは含みません。シェーダーには作者のライセンスがそのまま適用されます。Shadertoy の標準ライセンスは商用利用を認めていません。

<p align="center">制作： <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
