using System;
using System.Collections.Generic;
using OpenCVForUnity.CalibModule;
using OpenCVForUnity.CoreModule;
using OpenCVForUnity.GeometryModule;
using OpenCVForUnity.ObjdetectModule;
using TekkyuAR.Box;
using UnityEngine;

namespace TekkyuAR.Vision
{
    /// <summary>The printed board for measuring the lens: a ChArUco board, its markers from a dictionary the box does not use.</summary>
    public static class LensBoard
    {
        public const int Columns = 7, Rows = 5;               // squares; (7-1)×(5-1) = 24 inner corners
        public const float SquareMillimetres = 33f;           // 231 × 165 mm: fits landscape A4
        public const int SquareModules = 9, MarkerModules = 7; // a 5×5 marker with its border is 7 modules, a module of white around it
        public const float MarkerMillimetres = SquareMillimetres * MarkerModules / SquareModules;
        public const int DictionaryId = Objdetect.DICT_5X5_100;

        public static CharucoBoard Create() => new CharucoBoard(new Size(Columns, Rows), SquareMillimetres / 1000f,
            MarkerMillimetres / 1000f, Objdetect.getPredefinedDictionary(DictionaryId));
    }

    /// <summary>
    /// Measures the lens from views of <see cref="LensBoard"/>: keeps the views <see cref="LensViewPicker"/> wants,
    /// then fits focal lengths, centre and radial distortion to all of them (OpenCV calibrateCamera).
    /// </summary>
    public sealed class LensCalibrator : IDisposable
    {
        readonly CharucoBoard board;
        readonly CharucoDetector detector;
        readonly Point3[] boardCorners;
        readonly LensViewPicker picker;
        readonly Size imageSize;
        readonly List<Mat> objectViews = new List<Mat>();
        readonly List<Mat> imageViews = new List<Mat>();
        readonly Mat charucoCorners = new Mat();
        readonly Mat charucoIds = new Mat();

        public LensCalibrator(int width, int height)
        {
            board = LensBoard.Create();
            detector = new CharucoDetector(board);
            using var corners = board.getChessboardCorners();
            boardCorners = corners.toArray();
            picker = new LensViewPicker(width, height);
            imageSize = new Size(width, height);
        }

        public int Views => picker.Count;
        public bool IsEnough => picker.IsEnough;
        public int LastCorners { get; private set; }
        public string Hint => picker.Hint();
        public string Progress => $"{picker.Count}/{LensViewPicker.EnoughViews} views, {picker.CoveredParts}/9 parts, {picker.Tilts}/4 tilts";

        /// <summary>Looks for the board; keeps the view when it adds something. The camera matrix only places the board for that choice.</summary>
        public bool Process(Mat gray, Mat cameraMatrix, MatOfDouble distortion, float time)
        {
            detector.detectBoard(gray, charucoCorners, charucoIds);
            LastCorners = (int)charucoIds.total();
            if (LastCorners < LensViewPicker.MinCorners) return false;

            var ids = new int[LastCorners];
            charucoIds.get(0, 0, ids);
            var xy = new float[LastCorners * 2];
            charucoCorners.get(0, 0, xy);
            var image = new Point[LastCorners];
            var corners = new Vector2[LastCorners];
            var objects = new Point3[LastCorners];
            for (var i = 0; i < LastCorners; i++)
            {
                image[i] = new Point(xy[2 * i], xy[2 * i + 1]);
                corners[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
                objects[i] = boardCorners[ids[i]];
            }
            var obj = new MatOfPoint3f(objects);
            var img = new MatOfPoint2f(image);
            if (!TryFacing(obj, img, cameraMatrix, distortion, out var facing, out var distance)
                || !picker.Offer(corners, facing, distance, time))
            {
                obj.Dispose(); img.Dispose();
                return false;
            }
            objectViews.Add(obj);
            imageViews.Add(img);
            return true;
        }

        /// <summary>The board's normal toward the camera (x right, y up, z ahead) and its distance.</summary>
        static bool TryFacing(MatOfPoint3f obj, MatOfPoint2f img, Mat cameraMatrix, MatOfDouble distortion, out Vector3 facing, out float distance)
        {
            facing = default; distance = 0f;
            using var rvec = new Mat();
            using var tvec = new Mat();
            if (!Geometry.solvePnP(obj, img, cameraMatrix, distortion, rvec, tvec)) return false;
            using var rotation = new Mat();
            Geometry.Rodrigues(rvec, rotation);
            var r = new double[9]; var t = new double[3];
            rotation.get(0, 0, r); tvec.get(0, 0, t);
            // The board's z runs into the sheet, away from the camera; the third column is that axis in the camera (y down)
            facing = new Vector3((float)-r[2], (float)r[5], (float)-r[8]);
            distance = (float)Math.Sqrt(t[0] * t[0] + t[1] * t[1] + t[2] * t[2]);
            return true;
        }

        /// <summary>Fits the lens to the kept views. Tangential distortion and k3 stay zero: a phone-like lens does not need them, and few views would overfit.</summary>
        public CameraIntrinsics Solve()
        {
            using var matrix = new Mat();
            using var distortion = new Mat();
            var rvecs = new List<Mat>();
            var tvecs = new List<Mat>();
            var rms = Calib.calibrateCamera(objectViews, imageViews, imageSize, matrix, distortion, rvecs, tvecs,
                Calib.CALIB_ZERO_TANGENT_DIST | Calib.CALIB_FIX_K3);
            foreach (var m in rvecs) m.Dispose();
            foreach (var m in tvecs) m.Dispose();
            var k = new double[9];
            matrix.get(0, 0, k);
            var d = new double[5];
            using (var flat = distortion.reshape(1, 1)) flat.get(0, 0, d);
            return new CameraIntrinsics
            {
                width = (int)imageSize.width, height = (int)imageSize.height,
                fx = k[0], fy = k[4], cx = k[2], cy = k[5],
                distortion = d, rms = rms, views = objectViews.Count,
            };
        }

        public void Dispose()
        {
            foreach (var m in objectViews) m.Dispose();
            foreach (var m in imageViews) m.Dispose();
            charucoCorners.Dispose();
            charucoIds.Dispose();
            detector.Dispose();
            board.Dispose();
        }
    }
}
