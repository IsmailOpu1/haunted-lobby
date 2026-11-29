using System;
using System.Collections.Generic;

namespace Haunted.Sim
{
    /// <summary>
    /// Where each thing sits in your bag, and which slot you chose (GDD 26.18). The server says what
    /// you have; the places are yours alone. Slots 0 to row - 1 are the bottom row, always on screen.
    /// A thing is an item's id, "salt", "camera" or "relic"; an empty slot is "".
    /// </summary>
    public class Bag
    {
        public readonly string[] Slots;
        public readonly int Row;
        /// <summary>The chosen slot of the bottom row, or -1 for empty hands.</summary>
        public int Chosen { get; private set; }

        public Bag(int slots, int row)
        {
            Slots = new string[slots];
            Row = row;
            Clear();
        }

        public void Clear()
        {
            for (int i = 0; i < Slots.Length; i++) Slots[i] = "";
            Chosen = -1;
        }

        /// <summary>What is in your hand: the chosen slot's thing, or "".</summary>
        public string Held { get { return Chosen < 0 ? "" : Slots[Chosen]; } }

        /// <summary>What you have now: things gone leave their slot, new ones take the first free slot, the rest stay put.</summary>
        public void Sync(ICollection<string> have)
        {
            for (int i = 0; i < Slots.Length; i++)
                if (Slots[i] != "" && !have.Contains(Slots[i])) Slots[i] = "";
            foreach (var thing in have)
            {
                if (Array.IndexOf(Slots, thing) >= 0) continue;
                // Never into the empty hand you chose: a thing must not appear in it by itself.
                int free = -1;
                for (int i = 0; i < Slots.Length && free < 0; i++) if (Slots[i] == "" && i != Chosen) free = i;
                if (free < 0 && Chosen >= 0 && Slots[Chosen] == "") free = Chosen;
                if (free >= 0) Slots[free] = thing;
            }
        }

        /// <summary>A number key: choose that slot of the bottom row, or put it away if it was chosen.</summary>
        public void Choose(int slot)
        {
            if (slot < 0 || slot >= Row) return;
            Chosen = Chosen == slot ? -1 : slot;
        }

        /// <summary>The wheel: the next slot along the bottom row, with empty hands between the last and the first.</summary>
        public void Step(int by)
        {
            int places = Row + 1;
            Chosen = ((Chosen + 1 + by) % places + places) % places - 1;
        }

        /// <summary>Dragging from one slot to another swaps them.</summary>
        public void Swap(int from, int to)
        {
            if (from < 0 || to < 0 || from >= Slots.Length || to >= Slots.Length) return;
            string thing = Slots[from];
            Slots[from] = Slots[to];
            Slots[to] = thing;
        }
    }
}
