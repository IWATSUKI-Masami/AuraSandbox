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

## 録画（デモ映像）

AURA 版には録画ボタンがない。XREAL 版の「● Rec」は XREAL SDK のキャプチャ機能を使っていて、Android XR（OpenXR）では使えないため。
AURA は光学透過なので、現実の景色はカメラを通らず目に直接届いている。部屋に実物大のシーンがある映像を撮るには、次のどれかになる。

| 方法 | 映るもの | 状況 |
|---|---|---|
| **スマホでレンズ越しに撮る** | 見えているとおり（部屋＋3D） | 一番手軽。スマホを片目の位置に固定し、ピントと露出を固定（長押しで AE/AF ロック）。明るすぎる部屋では 3D が薄くなる |
| AURA 本体の画面録画（クイック設定、または `adb shell screenrecord`） | 3D だけの可能性が高い | **未確認**。何が映るか試す必要がある |
| 第三者視点の映像と組み合わせる | 操作している人＋上のどちらか | 「手でつまんで動かしている」ことが伝わりやすい。動画編集で並べるかワイプにする |

カメラ映像と 3D を合成した録画が要るときは、XREAL 版を One Pro + Eye で使う（[XrealBeamSandbox の README](https://github.com/IWATSUKI-Masami/XrealBeamSandbox#録画デモ映像) の「録画」）。
ただし AURA ではなく XREAL の別機種の映像になる。

## 実機で分かった注意点（2026-12-10）

- 手の「狙い」は MetaAimHand と HandInteraction（`pointerPosition`）から届き、XRHandDevice の aim は 0 のまま。XRI の Hand Aim の割り当てに `<HandInteraction>` を追加している
- 遠くを指すレイは、手の Near-Far Interactor の Far Casting と PokeGestureDetector がオンのときだけ出る（テストシーンは当初オフにしていた）
- パネルを XRGrabInteractable（Rigidbody 付き）で動かそうとすると、レイがしなるだけで動かなかった。Rehere のパネルは Transform を直接動かす
- プロジェクトの移動や Library の作り直しで Android XR の OpenXR 機能が勝手にオフになることがある。Project Validation に「At least one interaction profile must be added」が出たら、File > Build Profiles で Android XR を選び直して Switch Profile する

詳しい経緯は親フォルダの `ProjectAura/CLAUDE.md`（Git 管理外）にある。
