using System;

namespace TekkyuAR.Box
{
    /// <summary>
    /// The camera's lens: focal lengths and image centre in pixels, and the radial distortion
    /// (k1, k2, p1, p2, k3), for one image size. Measured on the device with a printed ChArUco board.
    /// </summary>
    [Serializable]
    public struct CameraIntrinsics
    {
        public int width, height;
        public double fx, fy, cx, cy;
        public double[] distortion;
        /// <summary>Mean reprojection error of the measurement, pixels (0 for the guess).</summary>
        public double rms;
        public int views;

        public const double MaxRms = 1.5;          // pixels: a worse fit means a bent sheet or blurred views
        const double MinFocalOverWidth = 0.4;      // a fisheye
        const double MaxFocalOverWidth = 1.5;      // a narrow lens
        const double MaxCentreOffset = 0.15;       // of the image size
        const double MaxAspect = 1.1;              // fx / fy: square pixels

        /// <summary>The guess before any measurement: the focal length from the lens data sheet, the centre in the middle, no distortion.</summary>
        public static CameraIntrinsics Guess(int width, int height, double focalOverWidth) => new CameraIntrinsics
        {
            width = width, height = height,
            fx = focalOverWidth * width, fy = focalOverWidth * width,
            cx = width * 0.5, cy = height * 0.5,
            distortion = new double[5],
        };

        public bool Fits(int imageWidth, int imageHeight) => width == imageWidth && height == imageHeight;

        /// <summary>False, with the reason, when the measurement cannot be right.</summary>
        public bool IsPlausible(out string why)
        {
            why = null;
            if (width <= 0 || height <= 0) why = "no image size";
            else if (distortion == null || distortion.Length != 5) why = "no distortion";
            else if (rms > MaxRms) why = $"error {rms:F2} px is over {MaxRms} px";
            else if (fx < MinFocalOverWidth * width || fx > MaxFocalOverWidth * width) why = $"focal length {fx:F0} px is out of range";
            else if (fx / fy > MaxAspect || fy / fx > MaxAspect) why = $"fx {fx:F0} and fy {fy:F0} differ";
            else if (Math.Abs(cx - width * 0.5) > MaxCentreOffset * width || Math.Abs(cy - height * 0.5) > MaxCentreOffset * height)
                why = $"centre ({cx:F0}, {cy:F0}) is far from the middle";
            return why == null;
        }

        public override string ToString() =>
            $"{width}x{height} fx {fx:F1} fy {fy:F1} c ({cx:F1}, {cy:F1}) k [{(distortion == null ? "" : string.Join(", ", Array.ConvertAll(distortion, d => d.ToString("F3"))))}] " +
            $"error {rms:F2} px, {views} views";
    }
}
