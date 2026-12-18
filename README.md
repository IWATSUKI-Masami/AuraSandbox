# AuraSandbox

XREAL AURA（Android XR グラス）向けの Unity 検証プロジェクト。
ハンドトラッキングの動作確認用テストシーンと、[Rehere](https://github.com/IWATSUKI-Masami/Rehere)（1枚の写真から作った3Dシーンを実物大で表示するビューア）の AURA 版シーンが入っている。

Beam Pro + Air 2 Ultra（XREAL SDK）向けは別リポジトリ [XrealBeamSandbox](https://github.com/IWATSUKI-Masami/XrealBeamSandbox)。

## 構成

| 項目 | 値 |
|---|---|
| Unity | 6000.6.11f1（Unity 6.5 以上が必須）＋ Android Build Support |
| ビルドプロファイル | **Android XR**（`Assets/Settings/Build Profiles/Android XR.asset`） |
| パッケージ | Unity OpenXR: Android XR 1.5.1、XR Hands 1.10.0、XR Interaction Toolkit 3.7.0、glTFast 6.21.0、Rehere（`file:../../../Rehere/com.iwatsuki.rehere`） |
| OpenXR 機能（Android） | Android XR Support / Session / Camera (Passthrough) / **Planes** / Hand Tracking / Meta Hand Tracking Aim / Hand Interaction Profile / Foveated Rendering（任意扱い） |
| Player | IL2CPP / ARM64 / Vulkan / GameActivity / minSdk 26。パッケージ名 `com.example.aurasandbox` |

フォルダの配置（Rehere パッケージを相対パスで読むため、この位置関係で clone する）:

```
UnityProjects/
├── Rehere/                ← github.com/IWATSUKI-Masami/Rehere
└── ProjectAura/
    └── AuraSandbox/       ← このリポジトリ
```

## シーン

| シーン | 作り方 | 中身 |
|---|---|---|
| `Assets/Rehere/Scenes/RehereAura.unity` | `Tools > Rehere > Build AURA Scene` | Rehere。写真の3Dシーンを床に実物大で置き、物体を手のレイでつかんで動かせる。操作パネル付き |
| `Assets/TekkyuAR/Scenes/TekkyuAR.unity` | `Tools > TekkyuAR > Build AURA Scene` | TekkyuAR（2013 年の TekkyuAR の AURA 版）。マーカーを貼った本物の箱に迷路を重ね、箱を傾けて鉄球をゴールへ転がす（3 ステージ）。下の「TekkyuAR」 |
| `Assets/Scenes/SampleScene.unity` | 手で編集 | テストシーン。透過表示・ハンドリグ（近くでつかむ・指で押す・レイ）・机の上のつかめる物・押しボタン |

Rehere のシーンはテストシーンをもとに作る（透過カメラ、AR Session、ハンドリグ、許可の要求を引き継ぎ、デモ用の物を外して Rehere を足す）。
共通パッケージ（Rehere）を変えたら、ビルド前にシーンを作り直す。

## Editor で試す（XR Interaction Simulator）

グラスなしで、Play Mode の中でキーボードとマウスを使って頭と手を動かせる（XRI 3.7.0 のサンプル。
`XRDeviceSimulatorSettings` で Editor の Play Mode にだけ自動で出る設定にしてあり、APK には入らない）。

1. `Assets/Rehere/Scenes/RehereAura.unity`（またはテストシーン）を開いて ▶
2. Game ビューをクリックしてから操作する

| 操作 | キー |
|---|---|
| 移動（前後左右・上下） | W / S / A / D、Q / E |
| 見回す・向きを変える | 右ボタンを押したままマウスを動かす（または矢印キー） |
| 動かす対象の切り替え | Tab（頭 → 左手 → 右手…）。`[` 左手、`]` 右手、`H` 頭 |
| つかむ・押す | 手を選んだ状態で左クリック、またはピンチ = `M`、つかむ = `K`、指で押す = `N`、開く = `O` |
| 手とコントローラーの切り替え | `Y`（左下の Input Selection を開閉） |
| 動きを1軸に限定 | `V`（X）/ `C`（Y）/ `Z`（Z）を押しながら |
| 位置を戻す | `R` |

Play Mode では平面検出が動かないので、床は「目の高さから推定」になる。手の揺れや透過での見え方は実機でしか分からない。

## ビルドと実機への転送

```bash
P="<このフォルダのフルパス>"
unity command build run --profile-name "Android XR" --scenes '["Assets/Rehere/Scenes/RehereAura.unity"]' \
  --output-path Builds/RehereAura.apk --confirm true --project-path "$P"
unity command build status --project-path "$P"      # status: completed まで待つ
```

AURA の設定 → 開発者向けオプションで「USB デバッグ」をオンにし、コンピュートパックを PC に USB でつなぐ:

```powershell
$adb = "C:\Program Files\Unity\Hub\Editor\6000.6.11f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
& $adb devices                              # Android_XR_Puck と表示される
& $adb install -r Builds\RehereAura.apk
& $adb shell pm grant com.example.aurasandbox android.permission.HAND_TRACKING
& $adb shell pm grant com.example.aurasandbox android.permission.SCENE_UNDERSTANDING_COARSE
& $adb shell am start -n com.example.aurasandbox/com.unity3d.player.UnityPlayerGameActivity
& $adb logcat -s Unity                      # Rehere のログは "[Rehere]" で始まる
```

アプリは起動時にハンドトラッキングと平面検出の許可を求める。手がまだ使えない状態でダイアログが出るため押しにくく、テスト中は上の `pm grant` で許可しておくと早い。

## 操作（Rehere）

- 物体：手のひらを前に向けるとレイが出る。ピンチでつかんで移動、両手でつかむと回転・拡大縮小
- パネル：上のタイトルバーで移動、右下の角で拡大縮小。手で置いた場所にとどまる
  - ◀ Scene / Scene ▶：シーンの切り替え　In front：いま見ている方向に置き直す（パネルも目の前に戻る）
  - Floor ▲▼：床の高さを 5cm ずつ補正　Reset：読み直し（物体を写真どおりの位置に戻す）
  - ● Rec：画面録画の開始・停止（下の「録画」）

## TekkyuAR

SMDLab の [TekkyuAR (2013)](https://www.youtube.com/watch?v=R0BPjAOxSRo)（紙の箱のマーカーに AR の立体迷路を重ね、箱を回して鉄球を転がす）を
AURA 向けに作り直したもの。旧作はスマートフォンの画面越しに遊んだが、AURA では手に持った本物の箱に、目で見たまま迷路が重なる（光学透過、両手は空いたまま）。
マーカーを貼ったティッシュ箱を傾けると、重い鉄球が転がる。

- **デモ動画（AURA 版）**：[TekkyuAR × XREAL AURA](https://www.youtube.com/watch?v=lewD-XjMsFY)
  （マーカーを貼ったティッシュ箱に迷路を重ね、箱の中・ふたの上・ピラミッドの 3 ステージを遊ぶ。AURA 本体の画面録画）

- **遊び方**：箱を目の高さ、30〜40cm 先に持ち、傾けて鉄球を緑の枠（ゴール）に入れる。玉が枠に半分以上入ればクリアで、次のステージに進む。
  全ステージを通した合計タイムと、ステージごとのベストタイムが端末に残る
- **ステージ**（`Stages.cs`）
  1. **箱の中の迷路**：箱の中をマスに分けた立体迷路（ティッシュ箱で 8×2×4、薄い辺は 2 段）。迷路は乱数の深さ優先探索で作る完全迷路（`Maze.cs`）
  2. **ふたの上の迷路**：箱のふたの上に、約 4.5cm のマスで低い壁の迷路を置いたジオラマ。途中にチェックポイント
  3. **ピラミッド**：ふたの上の台に 3 段のピラミッド。坂を上って段を回り、頂上のゴールへ。段ごとにチェックポイント
  - ジオラマ（`Diorama.cs`）の外周や段の端は、垂直な壁ではなく外へ上る約 20° の斜面。ゆっくり当たれば戻ってくるが、
    箱を端へ 20° 以上傾けたり勢いよく当てたりすると乗り越えて落ちる
  - 落ちると、通ったチェックポイントのうち最後のものから再開する（下の段に落ちた場合も含む）
- **鉄球**：直径 1.8cm の重い鉄の玉。ゆっくり重く転がり、止まれば止まったままになる（`BallSimulation.cs`）。
  鉄球は、動かない別の物理用の迷路（地下 1000m）の中を、箱の向きに合わせて回した重力で転がり、表示用の迷路に位置を写す。
  手で速く回しても壁をすり抜けない
- **音と演出**：転がるとゴロゴロ、壁に当たるとゴン（同じ壁にもたれている間は鳴らない）。当たった所に星が散る（`ImpactStars.cs`）。
  音のファイルは配布できないので **リポジトリに入れていない**（`Assets/TekkyuAR/Resources/Sounds/TekkyuRoll`・`TekkyuImpact` に置く。
  無ければ転がる音は無し、当たる音は合成音）
- **ボタン**（下の段、左から）：新規（新しい迷路）／戻す（鉄球をスタートへ）／学習（箱を学習し直す）／校正（カメラの取り付け位置の校正）／
  レンズ（レンズの測定）／立方体・箱（モードの切り替え）／終了（3 秒以内に 2 回押すとアプリを終わる）。右上の English／日本語 で表示の言語を切り替える
- **立方体モード**：OpenCV が無い環境や箱が無い時は、目の前に浮かぶ透明なキューブを手でつかんで回して遊ぶ（旧来の遊び方）。
  このモードではボタンが サイズ（3→4→5）／ここへ（キューブを目の前に戻す）に変わる
- **ビルド**：`Tools > TekkyuAR > Build APK`（またはコマンド）で `Builds/TekkyuAR.apk`。パッケージ名は `com.smdlab.tekkyuar`。
  Rehere を上書きしないように、ビルド中だけパッケージ名・製品名・シーン一覧を差し替え、終わったら戻す
- **権限**：初回起動で求めるのはハンドトラッキング（「目、顔、体の動きのトラッキングと周囲のスキャン」）だけ。
  Foveated Rendering が足す目のトラッキングの権限は、TekkyuAR のビルドでだけマニフェストから外している（`TekkyuARManifest.cs`。
  AURA にはアイトラッキングが無く、外さないと「目の動きの正確なトラッキング」の確認がゲームの手前に出る）

### 箱の追跡（ArUco マーカー）

手に持った本物の箱に、その形の迷路が重なる。AURA の前面カメラ（WebCamTexture = Camera2、1280×720）で箱のマーカーを追う。

- **必要なもの**：OpenCV for Unity（Enox Software）（有料アセット。
  **リポジトリには入れない**、`.gitignore` 済み）を `Assets/OpenCVForUnity` にインポートする。あると `TekkyuAR/Editor/OpenCvSwitch.cs` が
  `Assets/csc.rsp`（これも入れない）に `TEKKYU_OPENCV` を書き、`TekkyuAR.Vision` がコンパイルされる。無い環境では立方体モードだけでビルドできる
- **ティッシュ箱（おすすめ。決まった貼り方、学習なし）**：`Tools > TekkyuAR > Make Tissue Box Sheet` で
  `Docs/TekkyuAR_TissueBox_226x116x52.pdf`（A4 横 3 枚、226×116×52mm の箱用）。**実寸（100%）で印刷**し、面ごとのパネルを切って縁に合わせて貼る
  （上の面は取り出し口ごと覆う。ID 30〜41、側面 40mm・上下 70mm）。このマーカーが 1 枚でも見えると決まった箱モデル（`BoxLayout.cs`）に
  切り替わり、すぐ迷路が出る。起動直後に「学習 0/6」と出ていても、箱を見せればよい
- **ほかの箱（学習する）**：`Tools > TekkyuAR > Make Marker Sheet` で `Docs/TekkyuAR_Markers_A4_20mm.pdf`（ArUco 4x4_50、ID 0〜23、黒い正方形 20mm）。
  各面に 1 枚以上（大きい面は 2 枚あると安定）、向き・位置は自由。ID は重複させない。箱をゆっくり回して全 6 面をカメラに見せると、
  隣り合う面のマーカー同士の位置関係がつながり、箱の大きさが決まって迷路が出る（`BoxModelBuilder.cs`）。結果は端末に残る。学習でやり直し。
  学習中は HUD の上で小さなワイヤーフレームの箱が回し方を見せる
- **レンズの測定**：`Tools > TekkyuAR > Make Lens Board Sheet` で ChArUco ボードを印刷し、レンズを押してボードを視野のあちこちに動かし、
  いろいろな向きに傾ける。焦点距離と歪みが端末に残る（`LensCalibrator.cs`）
- **校正**：カメラはグラスの中心から少しずれている。校正を押すと迷路が消え、同じ大きさのワイヤーフレームの箱が重なる。オレンジに点滅する角を
  右手の人差し指の先で触って止める（大きくなって緑に変わる）。違う角 6 か所で終わる（`MountCalibrator.cs`、指先と見えた角の対応から
  位置・向き・焦点距離の倍率を求める）。結果は端末に残る。もう一度押す（停止）と中止
- **見え方**：レンズの測定と校正のあとは、実物の箱とバーチャルの迷路はほぼ重なる。画面録画はパススルーカメラの映像に CG を合成するので、
  目で見るより少しずれて映る
- **モード**：鉄球と時計が動くのは遊んでいる時だけ。学習・校正中とマーカーを見失った時は止まる（「一時停止：箱のマーカーをカメラに見せて」）。
  実行中のモードのボタンはオレンジに点き、押したボタンは一瞬白く光る。仮想の手は出さず、レイは HUD を指している時だけ出る（`HiddenHands.cs`）

```bash
unity command script eval --caller plugin --skill unity-cli --project-path "$P" --timeout 1500 \
  --code 'return TekkyuAR.Editor.TekkyuARBuild.Build();'
```

```powershell
& $adb install -r Builds\TekkyuAR.apk
& $adb shell pm grant com.smdlab.tekkyuar android.permission.HAND_TRACKING
& $adb shell am start -n com.smdlab.tekkyuar/com.unity3d.player.UnityPlayerGameActivity
& $adb logcat -s Unity                      # TekkyuAR のログは "[TekkyuAR]" で始まる
```

## 録画（デモ映像）

AURA では、Android の画面録画で **パススルーのカメラ映像と 3D が合成された映像**が録れる（2026-12-14 に確認）。
光学透過なので目には景色が直接届いているが、録画にはパススルーカメラの映像が使われる。

![AURA で録った Rehere のデモ映像のフレーム](https://github.com/IWATSUKI-Masami/Rehere/blob/main/docs/aura_demo.jpg?raw=true)

**デモ映像**（2026-12-14、「● Rec」で撮影、30 秒、1920×1200）: cafe-couple のシーンを研究室の本棚の前に置き、
パネルを脇へ寄せて部屋を見回してから、近づいてテーブルのカップをのぞき込む。動画は大きいので git には入れず、
[YouTube](https://youtu.be/hkO6dlGJTVY) で見られる（元のファイルは Rehere の `recordings/aura_demo_Rehere_20261214_142209.mp4`）（説明は [Rehere の README](https://github.com/IWATSUKI-Masami/Rehere#録画デモ映像)）。

録り方は 3 つ。

**アプリの「● Rec」**（パネルの下の段）：押すとシステムの確認ダイアログが出るので「開始」を押す。ボタンが「■ Stop」になったら録画中で、
もう一度押すと止まる。1920×1200 で `/sdcard/Movies/Rehere/Rehere_<日時>.mp4` に保存される（ギャラリーにも出る）。
Android の決まりで、確認ダイアログは録画のたびに出る。仕組みは MediaProjection の前面サービス
（`Assets/Plugins/Android/*.java`、manifest は `RehereRecorder.androidlib`、Unity 側は `Assets/Rehere/Scripts/RehereAuraRecorder.cs`）。

**クイック設定**：クイック設定の「スクリーン レコーダー」で開始・停止する（ランチャー右上の調整アイコン、
または PC から `adb shell cmd statusbar expand-settings` で開ける）。1920×1080 で `/sdcard/Movies/screen-<日時>.mp4` に保存され、
長さの制限もない（74 秒で確認）。システムの画面（設定やランチャー）も映るので、編集で切る。

**PC から録る**（コンピュートパックを USB でつないだ状態で）:

```powershell
& $adb shell screenrecord --time-limit 60 /sdcard/rehere.mp4     # 最長 180 秒。Ctrl+C で早めに止められる
& $adb pull /sdcard/rehere.mp4 .
```

- 既定の画面と、グラスの画面（`adb shell cmd display get-displays` の "XREAL 1 Ultra"、`--display-id <uniqueId の数字>`）のどちらでも同じ合成映像が録れた
- パネルや手のレイも映る。音声は入らない
- 第三者視点（操作している人）の映像と並べると、「手でつまんで動かしている」ことが伝わりやすい

## 実機で分かった注意点（2026-12-10）

- 手の「狙い」は MetaAimHand と HandInteraction（`pointerPosition`）から届き、XRHandDevice の aim は 0 のまま。XRI の Hand Aim の割り当てに `<HandInteraction>` を追加している
- 遠くを指すレイは、手の Near-Far Interactor の Far Casting と PokeGestureDetector がオンのときだけ出る（テストシーンは当初オフにしていた）
- パネルを XRGrabInteractable（Rigidbody 付き）で動かそうとすると、レイがしなるだけで動かなかった。Rehere のパネルは Transform を直接動かす
- プロジェクトの移動や Library の作り直しで Android XR の OpenXR 機能が勝手にオフになることがある。Project Validation に「At least one interaction profile must be added」が出たら、File > Build Profiles で Android XR を選び直して Switch Profile する

詳しい経緯は親フォルダの `ProjectAura/CLAUDE.md`（Git 管理外）にある。
