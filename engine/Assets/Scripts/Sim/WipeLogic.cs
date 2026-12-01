using System;
using System.Text;

namespace Haunted.Sim
{
    /// <summary>
    /// Wipe the fogged mirror with your bare palm (GDD 26.18): hold the button and move the mouse, and
    /// the hand follows with a little weight. It clears what is under it as it moves; rubbed too fast
    /// it only smears. What is wiped stays so. Its numbers are config.tasks.hands.wipe.
    /// </summary>
    public class WipeLogic
    {
        /// <summary>The hand is laid down again at least this often along its way, so no frame rate leaves gaps.</summary>
        const double StampM = 0.012;
        /// <summary>The middle of the palm clears fully, its edge less and less.</summary>
        const double FullShare = 0.55;

        /// <summary>The fog on each fine patch of glass, row by row from the bottom left: 1 fogged, 0 clean.</summary>
        public readonly float[] Fog;
        public readonly int Cols, Rows;
        /// <summary>Where the palm is, in meters from the glass's middle, and whether it is on the glass.</summary>
        public double U, V;
        public bool On { get; private set; }
        /// <summary>How fast the palm moves, smoothed (m/s), and which way it moved this frame (m).</summary>
        public double Pace { get; private set; }
        public double MovedU { get; private set; }
        public double MovedV { get; private set; }
        /// <summary>Counts up whenever the fog changes.</summary>
        public int Changes { get; private set; }
        /// <summary>The reflection has had its chance to go wrong.</summary>
        public bool Asked;
        /// <summary>How often you started at it: friends see it.</summary>
        public int Starts;
        double wantU, wantV, settled, sum;

        public WipeLogic()
        {
            Cols = HandsConfig.I("wipe", "fineCols");
            Rows = HandsConfig.I("wipe", "fineRows");
            Fog = new float[Cols * Rows];
            for (int i = 0; i < Fog.Length; i++) Fog[i] = 1;
            sum = Fog.Length;
        }

        static double N(string key) { return HandsConfig.N("wipe", key); }

        public double ClearPct { get { return 100 * (1 - sum / Fog.Length); } }
        public bool Clear { get { return ClearPct >= N("clearPct"); } }
        public bool Done { get { return Clear && settled >= N("settleSec"); } }
        public bool Smearing { get { return On && Pace > N("maxMPerSec"); } }
        /// <summary>Where the palm is, as shares of its reach (-1 to 1).</summary>
        public double ShareU { get { return U / N("reachXM"); } }
        public double ShareV { get { return V / N("reachYM"); } }

        /// <summary>grab: where the crosshair meets the glass (null off it): the palm goes there when you press. dragX, dragY: pixels right and down.</summary>
        public void Update(double dt, FacePoint grab, bool holding, double dragX, double dragY)
        {
            MovedU = MovedV = 0;
            if (dt <= 0) return;
            if (Clear)
            {
                On = false;
                Pace = 0;
                settled += dt;
                // The last wisps go by themselves.
                float left = (float)Math.Exp(-dt * 4 / N("settleSec"));
                sum = 0;
                for (int i = 0; i < Fog.Length; i++) sum += Fog[i] *= left;
                Changes++;
                return;
            }
            double w = N("reachXM"), h = N("reachYM");
            if (!holding)
            {
                On = false;
                Pace = 0;
                return;
            }
            if (!On)
            {
                On = true;
                if (grab != null) { U = HandsMath.Clamp(grab.U, -w, w); V = HandsMath.Clamp(grab.V, -h, h); }
                wantU = U;
                wantV = V;
                Pace = 0;
            }
            wantU = HandsMath.Clamp(wantU + dragX * N("mPerPx"), -w, w);
            wantV = HandsMath.Clamp(wantV - dragY * N("mPerPx"), -h, h);
            double k = 1 - Math.Exp(-N("followPerSec") * dt), du = (wantU - U) * k, dv = (wantV - V) * k;
            double far = Math.Sqrt(du * du + dv * dv), most = N("maxHandMPerSec") * dt;
            if (far > most) { du *= most / far; dv *= most / far; far = most; }
            Pace += (far / dt - Pace) * (1 - Math.Exp(-dt / N("paceSec")));
            MovedU = du;
            MovedV = dv;
            if (far <= 0) return;
            double rate = Pace > N("maxMPerSec") ? N("smearPerM") : N("clearPerM");
            int stamps = Math.Max(1, (int)Math.Ceiling(far / StampM));
            for (int s = 1; s <= stamps; s++) Stamp(U + du * s / stamps, V + dv * s / stamps, rate * far / stamps);
            U += du;
            V += dv;
            Changes++;
        }

        void Stamp(double u, double v, double amount)
        {
            double w = N("widthM"), h = N("heightM"), bx = N("brushXM"), by = N("brushYM");
            int c0 = Math.Max(0, (int)(((u - bx) / w + 0.5) * Cols)), c1 = Math.Min(Cols - 1, (int)(((u + bx) / w + 0.5) * Cols));
            int r0 = Math.Max(0, (int)(((v - by) / h + 0.5) * Rows)), r1 = Math.Min(Rows - 1, (int)(((v + by) / h + 0.5) * Rows));
            for (int r = r0; r <= r1; r++)
                for (int c = c0; c <= c1; c++)
                {
                    double x = (((c + 0.5) / Cols - 0.5) * w - u) / bx, y = (((r + 0.5) / Rows - 0.5) * h - v) / by, d = Math.Sqrt(x * x + y * y);
                    if (d >= 1) continue;
                    int i = r * Cols + c;
                    float was = Fog[i];
                    if (was <= 0) continue;
                    double edge = d < FullShare ? 1 : (1 - d) / (1 - FullShare);
                    float now = was * (float)Math.Exp(-amount * edge);
                    if (now < 0.01f) now = 0;
                    Fog[i] = now;
                    sum -= was - now;
                }
        }

        /// <summary>You stepped away: what is wiped stays.</summary>
        public void Left()
        {
            On = false;
            Pace = 0;
        }

        /// <summary>The fog for friends: cols by rows from the top left, two hex digits each.</summary>
        public string Coarse()
        {
            int cols = HandsConfig.I("wipe", "cols"), rows = HandsConfig.I("wipe", "rows"), w = Cols / cols, h = Rows / rows;
            var s = new StringBuilder(cols * rows * 2);
            for (int r = rows - 1; r >= 0; r--)
                for (int c = 0; c < cols; c++)
                {
                    double all = 0;
                    for (int y = r * h; y < (r + 1) * h; y++) for (int x = c * w; x < (c + 1) * w; x++) all += Fog[y * Cols + x];
                    s.Append(((int)Math.Round(255 * all / (w * h))).ToString("x2"));
                }
            return s.ToString();
        }

        /// <summary>What Coarse made, back on a fine glass: smooth between its patches. False if it is not such a fog.</summary>
        public static bool Finer(string hex, float[] fine, int fineCols, int fineRows)
        {
            int cols = HandsConfig.I("wipe", "cols"), rows = HandsConfig.I("wipe", "rows");
            if (hex == null || hex.Length != cols * rows * 2) return false;
            var at = new float[cols * rows];
            for (int i = 0; i < at.Length; i++)
            {
                int hi = Uri.IsHexDigit(hex[i * 2]) ? Uri.FromHex(hex[i * 2]) : -1, lo = Uri.IsHexDigit(hex[i * 2 + 1]) ? Uri.FromHex(hex[i * 2 + 1]) : -1;
                if (hi < 0 || lo < 0) return false;
                at[(rows - 1 - i / cols) * cols + i % cols] = (hi * 16 + lo) / 255f;
            }
            for (int r = 0; r < fineRows; r++)
                for (int c = 0; c < fineCols; c++)
                {
                    double x = HandsMath.Clamp((c + 0.5) / fineCols * cols - 0.5, 0, cols - 1), y = HandsMath.Clamp((r + 0.5) / fineRows * rows - 0.5, 0, rows - 1);
                    int x0 = (int)x, y0 = (int)y, x1 = Math.Min(cols - 1, x0 + 1), y1 = Math.Min(rows - 1, y0 + 1);
                    double tx = x - x0, ty = y - y0;
                    fine[r * fineCols + c] = (float)((at[y0 * cols + x0] * (1 - tx) + at[y0 * cols + x1] * tx) * (1 - ty) + (at[y1 * cols + x0] * (1 - tx) + at[y1 * cols + x1] * tx) * ty);
                }
            return true;
        }
    }
}
