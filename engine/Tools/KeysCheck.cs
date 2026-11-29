using System;
using System.Collections.Generic;
using Haunted.Sim;

// Checks the key bindings (Sim/Keys.cs) as client/src/keys.test.ts checks keys.ts, test for test.
// Built with Windows' own C# compiler by check-sim.ps1.
static class KeysCheck
{
    static int failures;
    static string group = "";

    static void Expect<T>(T got, T want)
    {
        if (EqualityComparer<T>.Default.Equals(got, want)) return;
        failures += 1;
        Console.WriteLine("FAIL " + group + ": got " + got + ", want " + want);
    }

    class Memory : IKeyStore
    {
        readonly Dictionary<string, string> data = new Dictionary<string, string>();
        public string Get(string key) { string v; return data.TryGetValue(key, out v) ? v : null; }
        public void Set(string key, string value) { data[key] = value; }
    }

    static int Main(string[] args)
    {
        group = "starts with the default keys and treats left and right Shift alike";
        var k = new KeyBindings(new Memory());
        Expect(k.Code("use"), KeyBindings.Defaults["use"]);
        Expect(k.Is("ShiftRight", "run"), true);

        group = "swaps keys so no action is left without one, and remembers the change";
        var store = new Memory();
        k = new KeyBindings(store);
        Expect(k.Set("use", "KeyF"), true);
        Expect(k.Set("drop", "KeyF"), true);
        Expect(k.Code("drop"), "KeyF");
        Expect(k.Code("use"), "KeyG");
        Expect(new KeyBindings(store).Code("drop"), "KeyF");

        group = "refuses Esc and the debug keys";
        k = new KeyBindings(new Memory());
        Expect(k.Set("use", "Escape"), false);
        Expect(k.Code("use"), "KeyE");

        group = "names keys and rewrites hints with the player's keys, once each";
        k = new KeyBindings(new Memory());
        k.Set("use", "ShiftLeft");
        k.Set("run", "KeyQ");
        Expect(k.Hint("Hold E  Hide"), "Hold Shift  Hide");
        Expect(k.Hint("Hidden. Hold Shift to hold your breath, hold E to step out."), "Hidden. Hold Q to hold your breath, hold Shift to step out.");
        Expect(k.Hint("E  Pick up salt"), "Shift  Pick up salt");
        Expect(KeyBindings.KeyName("Digit2"), "2");
        Expect(KeyBindings.KeyName("Space"), "Space");

        group = "ignores a damaged save";
        store = new Memory();
        store.Set("keyBindings", "{not json");
        Expect(new KeyBindings(store).Code("use"), "KeyE");

        group = "keys saved before the bag: the old torch, camera and salt defaults give way to the bag's row";
        store = new Memory();
        store.Set("keyBindings", "{\"forward\":\"KeyW\",\"use\":\"KeyE\",\"drop\":\"KeyG\",\"flashlight\":\"Digit1\",\"camera\":\"Digit2\",\"salt\":\"Digit3\"}");
        k = new KeyBindings(store);
        Expect(k.Code("flashlight"), "KeyF");
        Expect(k.Code("slot1"), "Digit1");
        Expect(k.Code("slot3"), "Digit3");

        group = "keys saved before the bag: the player's own choices stay, and no two actions share a key";
        store = new Memory();
        store.Set("keyBindings", "{\"use\":\"KeyF\",\"drop\":\"KeyI\",\"run\":\"Digit4\",\"powers\":\"KeyQ\",\"flashlight\":\"Digit1\",\"camera\":\"KeyT\",\"salt\":\"Digit3\"}");
        k = new KeyBindings(store);
        Expect(k.Code("use"), "KeyF");
        Expect(k.Code("drop"), "KeyI");
        Expect(k.Code("run"), "Digit4");
        Expect(k.Code("powers"), "KeyQ");
        Expect(k.Code("give"), "KeyT");
        var used = new HashSet<string>();
        foreach (var a in KeyBindings.Actions) Expect(used.Add(KeyBindings.Side(k.Code(a[0]))), true);

        group = "a save made with the bag is read as it is, even the torch on 1";
        k.Set("flashlight", "Digit1");
        Expect(new KeyBindings(store).Code("flashlight"), "Digit1");

        Console.WriteLine(failures == 0 ? "KeysCheck: 8 tests passed" : "KeysCheck: " + failures + " failed");
        return failures == 0 ? 0 : 1;
    }
}
