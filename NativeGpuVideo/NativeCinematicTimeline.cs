using System;
using System.Globalization;

namespace Singularity.NativeGpuVideo
{
    public sealed class NativeCinematicTimeline
    {
        public const double RestoreSeconds = 20.0;
        public const double RestorePhotoSeconds = 19.3;
        public const double ShutdownHideSeconds = 6.0;
        public const double ShutdownFinalSeconds = 6.4;

        private const double RestoreRuptureSeconds = 5.15;
        private const double VoidDepthIntervalSeconds = 0.032;

        private readonly Func<double, double> smooth;

        /// <param name="smooth">
        /// The source application's smooth function. The supplied excerpt calls
        /// this function without defining its curve.
        /// </param>
        public NativeCinematicTimeline(Func<double, double> smooth)
        {
            this.smooth = smooth ?? throw new ArgumentNullException(nameof(smooth));
        }

        public sealed class Settings
        {
            public Settings(
                double devourSpeed,
                double devourBlast,
                double shutdownMs,
                double transitionMs)
            {
                DevourSpeed = devourSpeed;
                DevourBlast = devourBlast;
                ShutdownMs = shutdownMs;
                TransitionMs = transitionMs;
            }

            public double DevourSpeed { get; set; }
            public double DevourBlast { get; set; }
            public double ShutdownMs { get; set; }
            public double TransitionMs { get; set; }
            public bool Shutdown { get; set; }
            public bool Practical { get; set; }
            public bool Vibration { get; set; } = true;
            public bool ForegroundHasLargeWindow { get; set; }
            public bool ForegroundCoversCenter { get; set; }
            public string Style { get; set; } = "edge";
            public double SizePercent { get; set; } = 28.0;
            public double RotationDegrees { get; set; }
            public double DiscSpanPercent { get; set; } = 100.0;
        }

        public enum MatterOperation
        {
            Hold,
            Draw,
            Restore
        }

        public enum DepthVisibility
        {
            Keep,
            Show,
            Hide
        }

        public struct HoleGeometry
        {
            public double DiskDiameterPixels { get; internal set; }
            public double BaseScale { get; internal set; }
            public double RotationDegrees { get; internal set; }
            public double ScaleX { get; internal set; }
            public double DepthRadiusPixels { get; internal set; }
            public bool IsEdge { get; internal set; }
        }

        public struct HoleTransform
        {
            public HoleGeometry Geometry { get; internal set; }
            public double OffsetXPixels { get; internal set; }
            public double OffsetYPixels { get; internal set; }
            public double Scale { get; internal set; }

            // A null opacity preserves the opacity from the preceding frame.
            public double? Opacity { get; internal set; }

            // Pass this as the extra argument to the configured disc-color filter.
            public double DiscLight { get; internal set; }
        }

        public struct VoidCarry
        {
            public VoidCarry(double scale, double light)
            {
                Scale = scale;
                Light = light;
            }

            public double Scale { get; }
            public double Light { get; }

            public static VoidCarry Neutral
            {
                get { return new VoidCarry(1.0, 1.0); }
            }
        }

        public struct VoidDepthRequest
        {
            public bool UpdateDue { get; internal set; }
            public bool DrawVideoDepth { get; internal set; }
            public double Seconds { get; internal set; }
            public double Intro { get; internal set; }
            public double RadiusPixels { get; internal set; }
            public double RotationRadians { get; internal set; }
            public bool IsEdge { get; internal set; }
        }

        public struct RuptureCenterGlow
        {
            public double OuterRadiusPixels { get; internal set; }
            public double CenterOpacity { get; internal set; }
            public double MiddleOpacity { get; internal set; }

            public const double CenterStop = 0.0;
            public const int CenterRed = 255;
            public const int CenterGreen = 239;
            public const int CenterBlue = 212;

            public const double MiddleStop = 0.3;
            public const int MiddleRed = 255;
            public const int MiddleGreen = 177;
            public const int MiddleBlue = 88;

            public const double OuterStop = 1.0;
            public const int OuterRed = 255;
            public const int OuterGreen = 160;
            public const int OuterBlue = 50;
            public const double OuterOpacity = 0.0;
        }

        public struct Sample
        {
            public HoleTransform Hole { get; internal set; }
            public MatterOperation Matter { get; internal set; }
            public double? MatterProgress { get; internal set; }
            public double? MatterRestoreSeconds { get; internal set; }
            public double? ShadeOpacity { get; internal set; }
            public DepthVisibility Depth { get; internal set; }
            public double? DepthOpacity { get; internal set; }
            public VoidCarry VoidCarry { get; internal set; }
            public double? RuptureSeconds { get; internal set; }
            public RuptureCenterGlow? CenterGlow { get; internal set; }

            // The caller supplies the captured photo when available.
            public bool DrawRestorePhoto { get; internal set; }

            // Transition signals for the caller's own state machine.
            public bool EnterVoid { get; internal set; }
            public bool ShutdownFinished { get; internal set; }
        }

        /// <summary>
        /// Selects the source asset name. A blast setting of 1 uses the
        /// effects-only rebirth asset. Non-100 speeds select suffixed assets.
        /// </summary>
        public static string DevourAsset(string phase, Settings settings)
        {
            string asset = phase == "rebirth" && settings.DevourBlast == 1.0
                ? "rebirth-fx"
                : phase;

            return settings.DevourSpeed == 100.0
                ? asset
                : asset + "-" + settings.DevourSpeed.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Maps elapsed restore seconds to the source restore timeline.
        /// Shutdown-final sampling uses its own elapsed clock.
        /// </summary>
        public static double RestoreTimeline(double elapsedSeconds, Settings settings)
        {
            double fixedSeconds = settings.DevourBlast == 1.0 ? 8.2 : 7.4;
            return elapsedSeconds <= fixedSeconds
                ? elapsedSeconds
                : fixedSeconds + (elapsedSeconds - fixedSeconds) * settings.DevourSpeed / 100.0;
        }

        public static double AbsorbDurationMilliseconds(Settings settings)
        {
            return settings.Shutdown
                ? settings.ShutdownMs
                : settings.Practical
                    ? settings.TransitionMs
                    : 1200000.0 / settings.DevourSpeed;
        }

        public static HoleGeometry DisplayDisk(double width, double height, Settings settings)
        {
            bool edge = settings.Style == "edge";
            double angle = edge ? NumberOr(settings.RotationDegrees, 0.0) : 0.0;
            double radians = angle * Math.PI / 180.0;
            double span = edge ? Clamp(settings.DiscSpanPercent, 70.0, 160.0) / 100.0 : 1.0;
            double ratio = edge ? 0.62 : 1.0;
            double cos = Math.Abs(Math.Cos(radians));
            double sin = Math.Abs(Math.Sin(radians));
            double x = cos * span + sin * ratio;
            double y = sin * span + cos * ratio;
            double size = NumberOr(settings.SizePercent, 28.0);
            double disk = Math.Min(
                width * size / 100.0,
                Math.Min(width * 0.96 / Math.Max(0.01, x), height * 0.96 / Math.Max(0.01, y)));
            double k = settings.Style == "top" ? 0.77 : 0.82;

            return new HoleGeometry
            {
                DiskDiameterPixels = disk,
                BaseScale = disk / k / 1440.0,
                RotationDegrees = angle,
                ScaleX = span,
                DepthRadiusPixels = disk / k / 2.0,
                IsEdge = edge
            };
        }

        /// <summary>
        /// Draw the matter renderer at MatterProgress and composite the hole video
        /// or disc texture over it. Center the source on the viewport, apply the
        /// sampled pixel translation, then use the sampled scale, rotation and
        /// local X scale in the source transform order.
        /// </summary>
        public Sample SampleAbsorb(
            double elapsedMilliseconds, double width, double height, Settings settings)
        {
            double u = Clamp(elapsedMilliseconds / AbsorbDurationMilliseconds(settings));
            double j = settings.Vibration ? Math.Sin(Math.PI * u) * 1.6 : 0.0;
            double? dark = settings.Practical
                ? (double?)smooth(Clamp((u - 0.8) / 0.2))
                : null;
            HoleGeometry geometry = DisplayDisk(width, height, settings);

            return new Sample
            {
                Hole = CreateHole(
                    geometry, 1.0, Math.Sin(u * 180.0) * j, Math.Cos(u * 157.0) * j,
                    dark.HasValue ? (double?)(1.0 - dark.Value) : null, 1.0),
                Matter = MatterOperation.Draw,
                MatterProgress = u,
                ShadeOpacity = dark,
                VoidCarry = VoidCarry.Neutral,
                EnterVoid = u == 1.0
            };
        }

        /// <summary>
        /// Initialize the caller's last depth-attempt time to a negative value.
        /// When UpdateDue is true, store Seconds and set depth availability to the
        /// projection result, or to false when DrawVideoDepth is false. Between
        /// attempts, reuse the previous availability and projected texture.
        /// </summary>
        public VoidDepthRequest SampleVoidDepth(
            double seconds, double lastDepthAttemptSeconds, bool holeIsVideo,
            double width, double height, Settings settings)
        {
            HoleGeometry geometry = DisplayDisk(width, height, settings);
            bool due = seconds - lastDepthAttemptSeconds >= VoidDepthIntervalSeconds
                || lastDepthAttemptSeconds < 0.0;

            return new VoidDepthRequest
            {
                UpdateDue = due,
                DrawVideoDepth = due && holeIsVideo,
                Seconds = seconds,
                Intro = smooth(Clamp(seconds / 2.2)),
                RadiusPixels = geometry.DepthRadiusPixels,
                RotationRadians = geometry.RotationDegrees * Math.PI / 180.0,
                IsEdge = geometry.IsEdge
            };
        }

        /// <summary>
        /// Retain the last matter frame in void. Keep the base video aligned
        /// beneath the projected void texture and apply DepthOpacity to the
        /// projection. When projection is unavailable, apply the sampled scale
        /// and light to the underlying hole. Retain VoidCarry for the restore.
        /// </summary>
        public Sample SampleVoid(
            double seconds, bool depthAvailable, double width, double height, Settings settings)
        {
            HoleGeometry geometry = DisplayDisk(width, height, settings);
            double intro = smooth(Clamp(seconds / 2.2));
            VoidCarry carry = depthAvailable
                ? VoidCarry.Neutral
                : new VoidCarry(
                    1.0 + intro * (0.008 * Math.Sin(seconds * 0.31)),
                    1.0 + intro * 0.035 * Math.Sin(seconds * 0.42));

            return new Sample
            {
                Hole = CreateHole(geometry, carry.Scale, 0.0, 0.0, null, carry.Light),
                Matter = MatterOperation.Hold,
                Depth = depthAvailable ? DepthVisibility.Show : DepthVisibility.Hide,
                DepthOpacity = depthAvailable ? (double?)intro : null,
                VoidCarry = carry
            };
        }

        public double RestoreShake(double seconds, Settings settings, double scale = 1.0)
        {
            if (!settings.Vibration || seconds < RestoreRuptureSeconds || seconds >= RestorePhotoSeconds)
                return 0.0;

            double mainAmplitude = settings.ForegroundHasLargeWindow || settings.ForegroundCoversCenter
                ? 3.8
                : 1.6;
            double main =
                mainAmplitude * smooth(Clamp((seconds - RestoreRuptureSeconds) / 0.45)) *
                (1.0 - smooth(Clamp((seconds - 12.6) / (RestorePhotoSeconds - 12.6))));
            double late =
                1.6 * smooth(Clamp((seconds - 16.5) / 0.6)) *
                (1.0 - smooth(Clamp((seconds - 18.5) / 0.8)));
            return (main + late) * scale;
        }

        public static double ShakePhase(double seconds)
        {
            double u = Math.Max(0.0, seconds - RestoreRuptureSeconds);
            return 58.0 * u - 1.55 * u * u;
        }

        /// <summary>
        /// Give MatterRestoreSeconds to the matter renderer's restore path.
        /// MatterProgress is the source's lastProgress value. Use the sampled
        /// hole transform for the video or disc layer and fade the retained
        /// projected void texture as directed by Depth and DepthOpacity.
        ///
        /// Clear the rupture and rebirth layers for each restore sample. Render
        /// the existing rupture effect at RuptureSeconds with the sampled disk
        /// diameter and current configuration. Composite CenterGlow over the
        /// rupture as a centered radial gradient. At DrawRestorePhoto, place the
        /// full-viewport capture at full opacity on the separate rebirth layer
        /// if the caller has a capture. The rupture implementation and texture
        /// playback are supplied by the caller.
        /// </summary>
        public Sample SampleRestore(
            double timelineSeconds, bool depthAvailable, VoidCarry voidCarry,
            double width, double height, Settings settings)
        {
            double t = Clamp(timelineSeconds, 0.0, RestoreSeconds);
            bool fadeDepth = depthAvailable && t < 0.45;
            double? depthOpacity = fadeDepth
                ? (double?)(1.0 - smooth(Clamp(t / 0.45)))
                : null;

            HoleGeometry geometry = DisplayDisk(width, height, settings);
            double opacity;
            double scale;
            double dx = 0.0;
            double dy = 0.0;
            double light = 1.0;

            if (t < 2.35)
            {
                double u = t / 2.35;
                double power = Math.Pow(u, 2.1);
                double amp = settings.Vibration ? power * 7.0 : 0.0;
                dx = Math.Sin(t * (29.0 + t * 14.0)) * amp;
                dy = Math.Cos(t * (37.0 + t * 17.0)) * amp * 0.65;
                opacity = 1.0;
                scale = 1.0 - 0.09 * power + 0.012 * Math.Sin(t * 18.0) * u;
                double carry = 1.0 - smooth(Clamp(t / 0.65));
                scale += (voidCarry.Scale - 1.0) * carry;
                light = 1.0 + (voidCarry.Light - 1.0) * carry + 0.42 * u * u;
            }
            else if (t < 2.8)
            {
                double v = Clamp((t - 2.35) / 0.45);
                opacity = 1.0 - smooth(v);
                scale = 0.91 + v * 0.30;
            }
            else if (t < RestoreRuptureSeconds)
            {
                opacity = 0.0;
                scale = 0.005;
            }
            else if (settings.Shutdown)
            {
                opacity = 0.0;
                scale = 0.005;
            }
            else
            {
                double v = smooth(Clamp((t - RestoreRuptureSeconds) / 6.2));
                opacity = v;
                scale = 0.005 + 0.995 * v;
                double amp = RestoreShake(t, settings) * 0.55;
                double f = ShakePhase(t);
                dx = amp * (Math.Sin(f) + 0.32 * Math.Sin(f * 1.57));
                dy = amp * (Math.Cos(f * 1.15) + 0.32 * Math.Cos(f * 1.43));
            }

            if (settings.ForegroundCoversCenter && t > 19.05)
                opacity *= 1.0 - smooth(Clamp((t - 19.05) / 0.95));

            return new Sample
            {
                Hole = CreateHole(geometry, scale, dx, dy, opacity, light),
                Matter = MatterOperation.Restore,
                MatterProgress = 1.0 - t / RestoreSeconds,
                MatterRestoreSeconds = t,
                Depth = fadeDepth ? DepthVisibility.Keep : DepthVisibility.Hide,
                DepthOpacity = depthOpacity,
                VoidCarry = voidCarry,
                RuptureSeconds = t,
                CenterGlow = SampleCenterGlow(t, geometry.DiskDiameterPixels),
                DrawRestorePhoto = t >= RestorePhotoSeconds
            };
        }

        /// <summary>
        /// Samples the restore visuals on the shutdown-final clock and applies
        /// the shutdown shade and hole opacity overrides. Composite this frame
        /// before consuming ShutdownFinished.
        /// </summary>
        public Sample SampleShutdownFinal(
            double elapsedSeconds, bool depthAvailable, VoidCarry voidCarry,
            double width, double height, Settings settings)
        {
            double t = Math.Min(ShutdownFinalSeconds, elapsedSeconds);
            Sample sample = SampleRestore(t, depthAvailable, voidCarry, width, height, settings);
            sample.ShadeOpacity = smooth(Clamp((t - RestoreRuptureSeconds) / 0.85));

            if (t >= ShutdownHideSeconds)
            {
                HoleTransform hole = sample.Hole;
                hole.Opacity = 0.0;
                sample.Hole = hole;
            }

            sample.ShutdownFinished = t == ShutdownFinalSeconds;
            return sample;
        }

        private static RuptureCenterGlow? SampleCenterGlow(double t, double disk)
        {
            if (!(t >= RestoreRuptureSeconds && t < 9.15))
                return null;

            double u = Clamp((t - RestoreRuptureSeconds) / 4.0);
            double opacity = Math.Sin(Math.PI * u) * 0.58;
            double radius = Math.Max(2.0, disk * 0.075 * u);

            return new RuptureCenterGlow
            {
                OuterRadiusPixels = radius * 2.0,
                CenterOpacity = opacity,
                MiddleOpacity = opacity * 0.46
            };
        }

        private static HoleTransform CreateHole(
            HoleGeometry geometry, double scale, double dx, double dy, double? opacity, double light)
        {
            return new HoleTransform
            {
                Geometry = geometry,
                Scale = geometry.BaseScale * scale,
                OffsetXPixels = dx,
                OffsetYPixels = dy,
                Opacity = opacity,
                DiscLight = light
            };
        }

        private static double NumberOr(double value, double fallback)
        {
            return value == 0.0 || double.IsNaN(value) ? fallback : value;
        }

        private static double Clamp(double value, double min = 0.0, double max = 1.0)
        {
            return Math.Min(max, Math.Max(min, value));
        }
    }
}
