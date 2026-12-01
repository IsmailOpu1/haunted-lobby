using Haunted.Sim;
using System;

namespace Haunted.Game
{
    /// <summary>
    /// The small frights only this player sees (tasks-v2 section 6): the server is not told, so they give nothing
    /// away. Any two stand apart, and the player's options stretch the gaps or leave them all out.
    /// </summary>
    public class Scares
    {
        readonly Random dice = new Random();
        readonly double minGapSec, fewer;
        double last = double.NegativeInfinity;
        public readonly object Config;

        public Scares(object config)
        {
            Config = config;
            minGapSec = Json.Num(config, "minGapSec");
            fewer = Json.Num(config, "fewerFactor");
        }

        public static bool On { get { return Options.Scares != "none"; } }

        double Stretch { get { return Options.Scares == "fewer" ? fewer : 1; } }

        /// <summary>A gap between these, by the player's choice.</summary>
        public double Gap(double least, double most) { return (least + dice.NextDouble() * (most - least)) * Stretch; }

        /// <summary>One may happen now; saying yes takes its place in time.</summary>
        public bool Take(double now)
        {
            if (!On || now - last < minGapSec * Stretch) return false;
            last = now;
            return true;
        }
    }
}
