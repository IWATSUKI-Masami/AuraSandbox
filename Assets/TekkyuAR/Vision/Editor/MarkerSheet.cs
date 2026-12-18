using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenCVForUnity.CoreModule;
using OpenCVForUnity.ObjdetectModule;
using TekkyuAR.Box;
using UnityEditor;
using UnityEngine;

namespace TekkyuAR.Vision.Editor
{
    /// <summary>
    /// An A4 PDF of ArUco markers (DICT_4X4_50, ids 0..23) drawn as vector squares, so they print at an
    /// exact size: print at 100 % and stick them on a box, at least one on every face, any way round.
    /// The black squares are <see cref="MarkerMillimetres"/> wide, as the tracker expects; the 50 mm bar
    /// checks the print scale.
    /// </summary>
    public static class MarkerSheet
    {
        public const float MarkerMillimetres = 20f;
        const int Columns = 6, Rows = 4;
        const float CellMillimetres = 30f;
        const float CutMarginMillimetres = 3f; // white quiet zone the detector needs around the black square (a white box adds more)
        const float PageWidth = 210f, PageHeight = 297f;
        const int Modules = 6; // 4×4 bits and a one-module black border
        static string OutputPath => $"Docs/TekkyuAR_Markers_A4_{MarkerMillimetres:0}mm.pdf";

        [MenuItem("Tools/TekkyuAR/Make Marker Sheet")]
        public static string Make()
        {
            var page = new StringBuilder();
            var dictionary = Objdetect.getPredefinedDictionary(Objdetect.DICT_4X4_50);
            var left = (PageWidth - CellMillimetres * Columns) * 0.5f;
            var top = 25f;

            Text(page, left, top - 8f, 10f, $"TekkyuAR markers - ArUco 4x4_50, {MarkerMillimetres:0} mm. Print at 100% (actual size, no fit to page).");
            for (var id = 0; id < Columns * Rows; id++)
            {
                var cx = left + CellMillimetres * (id % Columns + 0.5f);
                var cy = top + CellMillimetres * (id / Columns + 0.5f);
                var x0 = cx - MarkerMillimetres * 0.5f;
                var y0 = cy - MarkerMillimetres * 0.5f;
                var module = MarkerMillimetres / Modules;
                foreach (var (row, column) in BlackModules(dictionary, id))
                    Box(page, x0 + column * module, y0 + row * module, module, module, fill: true);
                var m = CutMarginMillimetres;
                Box(page, x0 - m, y0 - m, MarkerMillimetres + 2 * m, MarkerMillimetres + 2 * m, fill: false);
                Text(page, x0 - m, y0 + MarkerMillimetres + m + 3.5f, 7f, $"ID {id}");
            }
            var barY = top + CellMillimetres * Rows + 6f;
            Box(page, left, barY, 50f, 2f, fill: true);
            Text(page, left + 53f, barY + 2f, 8f, "50 mm");

            return Write(OutputPath, PageWidth, PageHeight, page.ToString());
        }

        const float LandscapeWidth = 297f, LandscapeHeight = 210f;
        const float PanelGap = 10f;
        const float PanelTop = 18f;

        /// <summary>
        /// Three landscape A4 pages of panels for the fixed tissue-box layout: each panel is cut on its outline and
        /// glued flush with the edges of its face, so the markers land where <see cref="BoxLayout.Tissue"/> says.
        /// </summary>
        [MenuItem("Tools/TekkyuAR/Make Tissue Box Sheet")]
        public static string MakeTissue()
        {
            pageHeight = LandscapeHeight; // drawing flips y against the page height
            try { return DrawTissue(); }
            finally { pageHeight = PageHeight; }
        }

        static string DrawTissue()
        {
            var layout = BoxLayout.Tissue;
            var dictionary = Objdetect.getPredefinedDictionary(Objdetect.DICT_4X4_50);
            BoxLayout.Panel P(string name) => System.Array.Find(layout.panels, p => p.name == name);
            var pages = new List<string>();
            foreach (var (large, side) in new[] { ("TOP", "FRONT"), ("BOTTOM", "BACK") })
            {
                var page = new StringBuilder();
                Header(page, layout, pages.Count + 1);
                var a = P(large); var b = P(side);
                var x = (LandscapeWidth - a.size.x * 1000f) * 0.5f;
                DrawPanel(page, dictionary, a, x, PanelTop);
                DrawPanel(page, dictionary, b, x, PanelTop + a.size.y * 1000f + PanelGap);
                pages.Add(page.ToString());
            }
            {
                var page = new StringBuilder();
                Header(page, layout, 3);
                var left = P("LEFT"); var right = P("RIGHT");
                var x = (LandscapeWidth - (left.size.x + right.size.x) * 1000f - PanelGap) * 0.5f;
                DrawPanel(page, dictionary, left, x, PanelTop);
                DrawPanel(page, dictionary, right, x + left.size.x * 1000f + PanelGap, PanelTop);
                var y = PanelTop + left.size.y * 1000f + 14f;
                Box(page, x, y, 100f, 2f, fill: true);
                Text(page, x + 103f, y + 2f, 8f, "100 mm: check the print scale");
                y += 12f;
                foreach (var line in new[]
                {
                    "1. Print at 100% (actual size, no fit to page). Check the 100 mm bar.",
                    "2. Choose one long side of the box as FRONT. Cut every panel on its grey outline.",
                    "3. Glue each panel flush with the edges of its face, its ^ as marked:",
                    "   FRONT, BACK, LEFT, RIGHT: ^ toward the top.   TOP, BOTTOM: ^ toward the BACK edge.",
                    "   LEFT and RIGHT are the short sides as seen with FRONT facing you. TOP covers the opening.",
                    "4. Flat and smooth: a bent marker is found less often. Every box made this way works at once.",
                })
                {
                    Text(page, x, y, 9f, line);
                    y += 6f;
                }
                pages.Add(page.ToString());
            }
            {
                var page = new StringBuilder();
                Header(page, layout, 4);
                Text(page, 15f, 22f, 11f, "The finished box, seen from two corners: compare where each panel is and which way its markers turn.");
                var views = new[]
                {
                    (turn: Quaternion.identity, eye: new Vector3(1f, 0.9f, -1.2f),
                        caption: "As it stands, from the front-right corner: TOP, FRONT, RIGHT"),
                    // Turned over its long edge (FRONT goes away), seen from the near-left corner
                    (turn: Quaternion.AngleAxis(180f, Vector3.right), eye: new Vector3(-1f, 0.9f, -1.2f),
                        caption: "Turned upside down over its long edge: BOTTOM, BACK, LEFT"),
                };
                for (var i = 0; i < views.Length; i++)
                {
                    var cx = LandscapeWidth * (i + 0.5f) / views.Length;
                    DrawView(page, dictionary, layout, views[i].turn, views[i].eye, cx, 110f, ViewScale);
                    Text(page, cx - 62f, 185f, 9f, views[i].caption);
                }
                pages.Add(page.ToString());
            }
            return Write("Docs/TekkyuAR_TissueBox_226x116x52.pdf", LandscapeWidth, LandscapeHeight, pages.ToArray());
        }

        const int TissuePages = 4;
        const float ViewScale = 0.5f; // page millimetres per box millimetre in the drawings of the finished box

        static void Header(StringBuilder page, BoxLayout layout, int number) =>
            Text(page, 15f, 11f, 9f, $"TekkyuAR - {layout.name} mm - ArUco 4x4_50 - page {number}/{TissuePages} - print at 100%");

        /// <summary>
        /// The finished box drawn in parallel projection from a corner: its three faces toward the eye, each with
        /// its panel's markers and name, mapped onto the face by a PDF transform (so the drawing is the panel itself).
        /// </summary>
        static void DrawView(StringBuilder page, Dictionary dictionary, BoxLayout layout, Quaternion turn, Vector3 eye, float centerX, float centerY, float scale)
        {
            var toEye = eye.normalized;
            var right = Vector3.Cross(Vector3.up, -toEye).normalized;
            var up = Vector3.Cross(-toEye, right);
            // Box millimetres → page points, y up
            var k = scale * 72f / 25.4f;
            // The box is turned before it is looked at
            Vector2 Screen(Vector3 v) => new Vector2(Vector3.Dot(turn * v, right), Vector3.Dot(turn * v, up)) * k;
            foreach (var panel in layout.panels)
            {
                if (Vector3.Dot(turn * panel.normal, toEye) <= 0f) continue;
                var face = panel.normal * Mathf.Abs(Vector3.Dot(panel.normal, layout.size)) * 500f
                           + (panel.Right * panel.center.x + panel.up * panel.center.y) * 1000f;
                var a = Screen(panel.Right);
                var b = Screen(panel.up);
                var origin = Screen(face) + new Vector2(centerX, pageHeight - centerY) * (72f / 25.4f);
                page.Append($"q {F(a.x)} {F(a.y)} {F(b.x)} {F(b.y)} {F(origin.x)} {F(origin.y)} cm\n");
                DrawFace(page, dictionary, panel);
                page.Append("Q\n");
            }
        }

        /// <summary>A panel in its own millimetres, centred, y up: outline, markers, name and an up arrow.</summary>
        static void DrawFace(StringBuilder page, Dictionary dictionary, BoxLayout.Panel panel)
        {
            var w = panel.size.x * 1000f;
            var h = panel.size.y * 1000f;
            page.Append($"1 g 0.3 G 0.8 w {F(-w / 2)} {F(-h / 2)} {F(w)} {F(h)} re B\n");
            page.Append("0 g\n");
            foreach (var m in panel.markers)
            {
                var length = m.length * 1000f;
                var module = length / Modules;
                var left = (m.at.x - panel.center.x) * 1000f - length / 2;
                var top = (m.at.y - panel.center.y) * 1000f + length / 2;
                foreach (var (row, column) in BlackModules(dictionary, m.id))
                    page.Append($"{F(left + column * module)} {F(top - (row + 1) * module)} {F(module)} {F(module)} re f\n");
            }
            var x = -w / 2 + 3f;
            page.Append($"0.2 g BT /F1 8 Tf {F(x)} {F(-8f)} Td ({panel.name}) Tj ET\n");
            // ^ : the panel's up, as printed on it
            page.Append($"0.85 0.35 0 rg {F(x)} {F(0f)} m {F(x + 7f)} {F(0f)} l {F(x + 3.5f)} {F(8f)} l f\n");
        }

        /// <summary>
        /// A landscape A4 page with the ChArUco board that measures the lens (<see cref="LensBoard"/>). The squares
        /// are read from OpenCV's own drawing of the board, so the print matches what the detector expects.
        /// </summary>
        [MenuItem("Tools/TekkyuAR/Make Lens Board Sheet")]
        public static string MakeLensBoard()
        {
            pageHeight = LandscapeHeight;
            try { return DrawLensBoard(); }
            finally { pageHeight = PageHeight; }
        }

        static string DrawLensBoard()
        {
            const int pixelsPerModule = 4;
            var columns = LensBoard.Columns * LensBoard.SquareModules;
            var rows = LensBoard.Rows * LensBoard.SquareModules;
            var module = LensBoard.SquareMillimetres / LensBoard.SquareModules;
            var width = columns * module;
            var height = rows * module;
            var left = (LandscapeWidth - width) * 0.5f;
            var top = 22f;
            var page = new StringBuilder();
            using var board = LensBoard.Create();
            using var image = new Mat();
            board.generateImage(new Size(columns * pixelsPerModule, rows * pixelsPerModule), image, 0, 1);
            var pixel = new byte[1];
            for (var row = 0; row < rows; row++)
            {
                // Runs of black modules on a row become one rectangle each
                var start = -1;
                for (var column = 0; column <= columns; column++)
                {
                    var black = false;
                    if (column < columns)
                    {
                        image.get(row * pixelsPerModule + pixelsPerModule / 2, column * pixelsPerModule + pixelsPerModule / 2, pixel);
                        black = pixel[0] < 128;
                    }
                    if (black && start < 0) start = column;
                    if (!black && start >= 0)
                    {
                        Box(page, left + start * module, top + row * module, (column - start) * module, module, fill: true);
                        start = -1;
                    }
                }
            }
            Text(page, left, top - 8f, 10f,
                $"TekkyuAR lens board - ChArUco {LensBoard.Columns}x{LensBoard.Rows}, squares {LensBoard.SquareMillimetres:0} mm, ArUco 5x5_100. Print at 100% (actual size).");
            var y = top + height + 7f;
            Box(page, left, y, 100f, 2f, fill: true);
            Text(page, left + 103f, y + 2f, 8f, $"100 mm: check it, and that a square is {LensBoard.SquareMillimetres:0} mm");
            Text(page, left, y + 9f, 8f, "Glue it flat on cardboard: a bent sheet spoils the measurement.");
            Text(page, left, y + 14f, 8f, "In TekkyuAR press Lens, then hold the board in view and follow the panel: move it to every part of the view, and tilt it every way.");
            return Write($"Docs/TekkyuAR_LensBoard_{LensBoard.Columns}x{LensBoard.Rows}_{LensBoard.SquareMillimetres:0}mm.pdf", LandscapeWidth, LandscapeHeight, page.ToString());
        }

        static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>A panel: its cut outline, its markers at their places, and its name with ^ on the left.</summary>
        static void DrawPanel(StringBuilder page, Dictionary dictionary, BoxLayout.Panel panel, float x, float y)
        {
            var w = panel.size.x * 1000f;
            var h = panel.size.y * 1000f;
            Box(page, x, y, w, h, fill: false);
            foreach (var m in panel.markers)
            {
                var length = m.length * 1000f;
                // Panel coordinates: right along the page, up toward the top of the page
                var cx = x + w * 0.5f + (m.at.x - panel.center.x) * 1000f;
                var cy = y + h * 0.5f - (m.at.y - panel.center.y) * 1000f;
                var module = length / Modules;
                foreach (var (row, column) in BlackModules(dictionary, m.id))
                    Box(page, cx - length * 0.5f + column * module, cy - length * 0.5f + row * module, module, module, fill: true);
            }
            Text(page, x + 2.5f, y + h * 0.5f - 1f, 8f, panel.name);
            Text(page, x + 2.5f, y + h * 0.5f + 4f, 8f, "^ up");
        }

        static string Write(string relativePath, float width, float height, params string[] pages)
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", relativePath));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Pdf(pages, width, height));
            Debug.Log($"[TekkyuAR] Marker sheet: {path}");
            return path;
        }

        /// <summary>The black modules of a marker, row 0 at the top, read from OpenCV's own drawing.</summary>
        static IEnumerable<(int row, int column)> BlackModules(Dictionary dictionary, int id)
        {
            const int pixelsPerModule = 10;
            using var image = new Mat();
            Objdetect.generateImageMarker(dictionary, id, Modules * pixelsPerModule, image, 1);
            var pixel = new byte[1];
            for (var row = 0; row < Modules; row++)
            for (var column = 0; column < Modules; column++)
            {
                image.get(row * pixelsPerModule + pixelsPerModule / 2, column * pixelsPerModule + pixelsPerModule / 2, pixel);
                if (pixel[0] < 128) yield return (row, column);
            }
        }

        static float pageHeight = PageHeight;

        // Millimetres from the top-left of the page → PDF points from the bottom-left
        static string Pt(float mm) => (mm * 72f / 25.4f).ToString("0.###", CultureInfo.InvariantCulture);

        static void Box(StringBuilder s, float x, float y, float w, float h, bool fill)
        {
            s.Append(fill ? "0 g " : "0.6 G 0.3 w ");
            s.Append($"{Pt(x)} {Pt(pageHeight - y - h)} {Pt(w)} {Pt(h)} re {(fill ? "f" : "S")}\n");
        }

        static void Text(StringBuilder s, float x, float y, float size, string text) =>
            s.Append($"0.35 g BT /F1 {size.ToString(CultureInfo.InvariantCulture)} Tf {Pt(x)} {Pt(pageHeight - y)} Td ({text}) Tj ET\n");

        static byte[] Pdf(string[] pages, float width, float height)
        {
            // 1 catalog, 2 pages, 3 font, then a page and its contents for each page
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                $"<< /Type /Pages /Kids [{string.Join(" ", pages.Select((_, i) => $"{4 + 2 * i} 0 R"))}] /Count {pages.Length} >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            };
            for (var i = 0; i < pages.Length; i++)
            {
                objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Pt(width)} {Pt(height)}] /Contents {5 + 2 * i} 0 R /Resources << /Font << /F1 3 0 R >> >> >>");
                objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(pages[i])} >>\nstream\n{pages[i]}endstream");
            }
            var pdf = new StringBuilder("%PDF-1.4\n");
            var offsets = new List<int>();
            for (var i = 0; i < objects.Count; i++)
            {
                offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
                pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
            }
            var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
            pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
            foreach (var o in offsets) pdf.Append($"{o:D10} 00000 n \n");
            pdf.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            return Encoding.ASCII.GetBytes(pdf.ToString());
        }
    }
}
