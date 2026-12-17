using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OpenCVForUnity.CoreModule;
using OpenCVForUnity.ObjdetectModule;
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

            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputPath));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Pdf(page.ToString()));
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

        // Millimetres from the top-left of the page → PDF points from the bottom-left
        static string Pt(float mm) => (mm * 72f / 25.4f).ToString("0.###", CultureInfo.InvariantCulture);

        static void Box(StringBuilder s, float x, float y, float w, float h, bool fill)
        {
            s.Append(fill ? "0 g " : "0.6 G 0.3 w ");
            s.Append($"{Pt(x)} {Pt(PageHeight - y - h)} {Pt(w)} {Pt(h)} re {(fill ? "f" : "S")}\n");
        }

        static void Text(StringBuilder s, float x, float y, float size, string text) =>
            s.Append($"0.35 g BT /F1 {size.ToString(CultureInfo.InvariantCulture)} Tf {Pt(x)} {Pt(PageHeight - y)} Td ({text}) Tj ET\n");

        static byte[] Pdf(string content)
        {
            var objects = new[]
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Pt(PageWidth)} {Pt(PageHeight)}] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
                $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            };
            var pdf = new StringBuilder("%PDF-1.4\n");
            var offsets = new List<int>();
            for (var i = 0; i < objects.Length; i++)
            {
                offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
                pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
            }
            var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
            pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
            foreach (var o in offsets) pdf.Append($"{o:D10} 00000 n \n");
            pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            return Encoding.ASCII.GetBytes(pdf.ToString());
        }
    }
}
