using System;
using System.Collections.Generic;
using Haunted.Sim;

// Checks the bag's slots (Sim/Bag.cs, GDD 26.18). Built with Windows' own C# compiler by check-sim.ps1.
static class BagCheck
{
    static int failures;
    static string group = "";

    static void Expect<T>(T got, T want)
    {
        if (EqualityComparer<T>.Default.Equals(got, want)) return;
        failures += 1;
        Console.WriteLine("FAIL " + group + ": got " + got + ", want " + want);
    }

    static int Main(string[] args)
    {
        group = "new things fill the first free slots, and the rest stay put when one goes";
        var b = new Bag(15, 5);
        b.Sync(new List<string> { "salt", "camera", "I1" });
        Expect(string.Join(",", b.Slots, 0, 4), "salt,camera,I1,");
        b.Sync(new List<string> { "camera", "I1" });
        Expect(string.Join(",", b.Slots, 0, 4), ",camera,I1,");
        b.Sync(new List<string> { "camera", "I1", "I2" });
        Expect(string.Join(",", b.Slots, 0, 4), "I2,camera,I1,");

        group = "syncing the same things again changes nothing";
        b.Swap(0, 14);
        b.Sync(new List<string> { "I2", "I1", "camera" });
        Expect(b.Slots[14], "I2");
        Expect(b.Slots[0], "");

        group = "a number chooses, the same number puts away, and only the bottom row can be chosen";
        Expect(b.Held, "");
        b.Choose(1);
        Expect(b.Held, "camera");
        b.Choose(1);
        Expect(b.Chosen, -1);
        b.Choose(5);
        b.Choose(-1);
        Expect(b.Chosen, -1);

        group = "the wheel goes round through empty hands, both ways";
        b.Step(-1);
        Expect(b.Chosen, 4);
        b.Step(1);
        Expect(b.Chosen, -1);
        b.Step(1);
        Expect(b.Chosen, 0);
        b.Step(7);
        Expect(b.Chosen, 1);

        group = "a thing used up empties the hand, and the next thing does not jump into it";
        b.Clear();
        b.Sync(new List<string> { "salt" });
        b.Choose(0);
        b.Sync(new List<string>());
        Expect(b.Held, "");
        b.Sync(new List<string> { "I9" });
        Expect(b.Held, "");
        Expect(b.Slots[1], "I9");

        group = "every slot can be filled, even the chosen one when it is the last, and never twice";
        b.Clear();
        b.Choose(0);
        var all = new List<string>();
        for (int i = 0; i < 16; i++) all.Add("I" + i);
        b.Sync(all);
        Expect(new HashSet<string>(b.Slots).Count, 15);
        Expect(Array.IndexOf(b.Slots, ""), -1);

        group = "dragging swaps, and off the bag does nothing";
        string first = b.Slots[0], last = b.Slots[14];
        b.Swap(0, 14);
        Expect(b.Slots[0], last);
        Expect(b.Slots[14], first);
        b.Swap(0, 15);
        b.Swap(-1, 0);
        Expect(b.Slots[0], last);

        group = "a new night starts empty";
        b.Clear();
        Expect(b.Held, "");
        Expect(string.Join("", b.Slots), "");

        Console.WriteLine(failures == 0 ? "BagCheck: 8 tests passed" : "BagCheck: " + failures + " failed");
        return failures == 0 ? 0 : 1;
    }
}
