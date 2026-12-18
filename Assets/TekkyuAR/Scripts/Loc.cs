using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// English or Japanese on the panel. The code writes every message in English; the panel turns
    /// it into Japanese when it shows it, so the messages built elsewhere (the box tracker, the
    /// calibrator, the lens picker) need no change. The choice is kept on the device.
    /// </summary>
    public static class Loc
    {
        const string Key = "TekkyuAR.Language";

        static bool? japanese;

        /// <summary>Raised after the language changes, so the panel can show its texts again.</summary>
        public static event Action Changed;

        public static bool IsJapanese
        {
            get
            {
                japanese ??= PlayerPrefs.HasKey(Key)
                    ? PlayerPrefs.GetString(Key) == "ja"
                    : Application.systemLanguage == SystemLanguage.Japanese;
                return japanese.Value;
            }
            set
            {
                if (japanese == value) return;
                japanese = value;
                PlayerPrefs.SetString(Key, value ? "ja" : "en");
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        /// <summary>The label of the language button: the language it switches to.</summary>
        public static string OtherLanguageLabel => IsJapanese ? "English" : "日本語";

        public static string Text(string english) => IsJapanese ? ToJapanese(english) : english;

        static readonly Dictionary<string, string> Exact = new Dictionary<string, string>
        {
            // Buttons: a panel button holds about four Japanese characters
            ["New"] = "新規",
            ["Reset"] = "戻す",
            ["Learn"] = "学習",
            ["Calib"] = "校正",
            ["Lens"] = "レンズ",
            ["Stop"] = "停止",
            ["Here"] = "ここへ",
            ["Cube"] = "立方体",
            ["Box"] = "箱",
            ["Quit"] = "終了",
            ["Press Quit again to exit"] = "もう一度「終了」を押すと終わります",
            ["BEST"] = "ベスト",
            // Play
            ["Show the box's markers to the camera"] = "箱のマーカーをカメラに見せて",
            ["Paused: show the box's markers to the camera"] = "一時停止：箱のマーカーをカメラに見せて",
            ["Tilt the box to roll the ball"] = "箱を傾けて玉を転がそう",
            ["Roll the ball to the green goal"] = "玉を緑のゴールへ転がそう",
            ["Grab the cube and turn it"] = "立方体をつかんで回そう",
            ["Calibration stopped"] = "校正をやめました",
            ["Learn the box first"] = "先に箱を学習してください",
            ["Fell! Back to the checkpoint"] = "落ちた！ チェックポイントから",
            ["Fell! Back to the start"] = "落ちた！ スタートから",
            ["Checkpoint!"] = "チェックポイント！",
            // Stages
            ["Maze in the box"] = "箱の中の迷路",
            ["Maze on the lid"] = "天板の迷路",
            ["Pyramid"] = "ピラミッド",
            // Lens
            ["The camera is not ready yet"] = "カメラの準備がまだです",
            ["Hold the whole sheet 30-50 cm away"] = "ボード全体を 30〜50cm 先に持って",
            ["Lens measurement stopped"] = "レンズ測定をやめました",
            ["Show the whole sheet"] = "ボード全体を見せて",
            ["Nearer, farther, tilted"] = "近く・遠く・傾けて",
            // Learning a box
            ["Bring the box to eye level, 30-40 cm"] = "箱を目の高さ、30〜40cm 先に",
            ["Tilt to show two faces at once"] = "傾けて 2 面を同時に見せて",
            ["Good - hold this view (joining a face)"] = "その調子、そのまま（面をつないでいます）",
            ["Show a face, then tilt to its edge"] = "1 面を見せてから、端の面へ傾けて",
            ["Now show a face not learned yet"] = "まだ覚えていない面を見せて",
        };

        static readonly Dictionary<string, string> Places = new Dictionary<string, string>
        {
            ["top left"] = "左上", ["top"] = "上", ["top right"] = "右上",
            ["left"] = "左", ["middle"] = "中央", ["right"] = "右",
            ["bottom left"] = "左下", ["bottom"] = "下", ["bottom right"] = "右下",
        };

        static readonly Dictionary<string, string> Facings = new Dictionary<string, string>
        {
            ["left"] = "左", ["right"] = "右", ["up"] = "上", ["down"] = "下",
        };

        // Messages with numbers or nested messages; the first pattern that matches wins
        static readonly (Regex pattern, Func<Match, string> japanese)[] Patterns =
        {
            (new Regex(@"^LENS (.*)$"), m => "レンズ " + ToJapanese(m.Groups[1].Value)),
            (new Regex(@"^LEARN (\d+)/(\d+): (.*)$"), m => $"学習 {m.Groups[1]}/{m.Groups[2]}: {ToJapanese(m.Groups[3].Value)}"),
            (new Regex(@"^CALIB: touch the orange corner, hold \((\d+)/(\d+)\)$"),
                m => $"校正：オレンジの角に指先で触れて止める ({m.Groups[1]}/{m.Groups[2]})"),
            (new Regex(@"^Calibration failed \((.+) cm off\)\. Press Calib again$"),
                m => $"校正に失敗（{m.Groups[1]} cm ずれ）。もう一度「校正」を"),
            (new Regex(@"^Calibrated \((.+) cm\)$"), m => $"校正完了（{m.Groups[1]} cm）"),
            (new Regex(@"^Touch box corners with a fingertip and hold \((\d+)/(\d+)\)$"),
                m => $"指先で箱の角に触れて止める ({m.Groups[1]}/{m.Groups[2]})"),
            (new Regex(@"^Touch a different corner \((\d+)/(\d+)\)$"), m => $"別の角に触れて ({m.Groups[1]}/{m.Groups[2]})"),
            (new Regex(@"^STAGE (\d+)/(\d+): (.+?) - (.+)$"),
                m => $"ステージ {m.Groups[1]}/{m.Groups[2]} {ToJapanese(m.Groups[3].Value)}：{ToJapanese(m.Groups[4].Value)}"),
            (new Regex(@"^ALL CLEAR!  TOTAL (.+)$"), m => $"全ステージクリア！ 合計 {m.Groups[1]}"),
            (new Regex(@"^GOAL!  NEW BEST (.+)$"), m => $"ゴール！ 新記録 {m.Groups[1]}"),
            (new Regex(@"^GOAL!  (.+)$"), m => $"ゴール！ {m.Groups[1]}"),
            (new Regex(@"^(\d+)/(\d+): (.*)$"), m => $"{m.Groups[1]}/{m.Groups[2]}: {ToJapanese(m.Groups[3].Value)}"),
            (new Regex(@"^Lens not saved: (.*)$"), m => $"レンズは保存されませんでした: {m.Groups[1]}"),
            (new Regex(@"^Lens saved \(fx (\d+), (.+) px\): now Calib$"),
                m => $"レンズを保存（fx {m.Groups[1]}, {m.Groups[2]} px）: 次は校正を"),
            (new Regex(@"^Sheet to the (.+) of the view$"),
                m => Places.TryGetValue(m.Groups[1].Value, out var place) ? $"ボードを視野の{place}へ" : null),
            (new Regex(@"^Turn the sheet to face (left|right|up|down)$"), m => $"ボードを{Facings[m.Groups[1].Value]}に向けて"),
        };

        /// <summary>The Japanese for an English message, or the message itself when there is none.</summary>
        public static string ToJapanese(string english)
        {
            if (string.IsNullOrEmpty(english)) return english;
            if (Exact.TryGetValue(english, out var exact)) return exact;
            foreach (var (pattern, japanese) in Patterns)
            {
                var match = pattern.Match(english);
                if (!match.Success) continue;
                var text = japanese(match);
                if (text != null) return text;
            }
            return english;
        }
    }
}
