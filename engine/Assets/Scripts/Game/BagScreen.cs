using System;
using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace Haunted.Game
{
    /// <summary>
    /// The bag on screen (GDD 26.18): the bottom row of five always there, the rows above sliding up
    /// when it opens. While it is open the mouse moves a pointer over it instead of the view.
    /// </summary>
    public partial class Menus
    {
        /// <summary>A slot and the space after it, in the panel's pixels (Night.uss .bag-slot).</summary>
        public const float StepPx = 64;

        VisualElement bagCol, bagUpper, bagPointer;
        Label bagHint;
        readonly List<VisualElement> bagSlots = new List<VisualElement>();
        readonly List<Label> bagNames = new List<Label>(), bagCounts = new List<Label>();

        void BuildBag(int slots, int row)
        {
            bagCol = Div(nightLayer, "hud-col", "bag");
            bagHint = HudLine(bagCol, "", "bag-hint");
            bagUpper = Div(bagCol, "", "bag-upper");
            // Built bottom row first (slot 0 on), laid out with it lowest.
            var rows = new List<VisualElement>();
            for (int r = 0; r * row < slots; r++)
            {
                var line = Div(null, "bag-row", null);
                for (int i = r * row; i < Math.Min(slots, (r + 1) * row); i++)
                {
                    var slot = Div(line, "bag-slot", null);
                    if (r == 0) HudLine(slot, "bag-key", null, "");
                    bagNames.Add(HudLine(slot, "bag-name", null));
                    bagCounts.Add(HudLine(slot, "bag-count", null));
                    bagSlots.Add(slot);
                }
                rows.Add(line);
            }
            for (int r = rows.Count - 1; r > 0; r--) bagUpper.Add(rows[r]);
            bagCol.Add(rows[0]);
            bagPointer = Div(bagCol, "", "bag-pointer");
            Show(bagCol, false);
        }

        /// <summary>
        /// The slot under a point (right of the bag's middle, up from its bottom edge, in panel pixels), or -1.
        /// </summary>
        public static int BagSlotAt(Vector2 at, int slots, int row)
        {
            float left = at.x + row * StepPx / 2;
            if (left < 0 || at.y < 0) return -1;
            int col = (int)(left / StepPx), up = (int)(at.y / StepPx);
            int slot = up * row + col;
            return col < row && slot < slots ? slot : -1;
        }

        /// <summary>The bag as it is now; name gives a thing's name and how many (0: no number).</summary>
        public void SetBag(bool on, Bag bag, Func<string, KeyValuePair<string, int>> name, bool open, Vector2 pointer, int dragging, string hint)
        {
            if (bag == null) on = false;
            if (bagCol == null)
            {
                if (!on) return;
                BuildBag(bag.Slots.Length, bag.Row);
            }
            Show(bagCol, on);
            if (!on) return;
            int upperRows = (bag.Slots.Length + bag.Row - 1) / bag.Row - 1;
            bagUpper.style.height = open ? upperRows * StepPx : 0;
            int over = open ? BagSlotAt(pointer, bag.Slots.Length, bag.Row) : -1;
            for (int i = 0; i < bagSlots.Count; i++)
            {
                string thing = bag.Slots[i];
                var n = thing == "" ? new KeyValuePair<string, int>("", 0) : name(thing);
                Set(bagNames[i], n.Key);
                Set(bagCounts[i], n.Value > 0 ? "×" + n.Value : "");
                bagSlots[i].EnableInClassList("chosen", i == bag.Chosen);
                bagSlots[i].EnableInClassList("over", i == over);
                bagSlots[i].EnableInClassList("dragged", i == dragging);
                if (i < bag.Row) Set(bagSlots[i].Q<Label>(className: "bag-key"), Options.Keys.Name("slot" + (i + 1)));
            }
            Set(bagHint, hint ?? ""); Show(bagHint, !string.IsNullOrEmpty(hint));
            Show(bagPointer, open);
            bagPointer.style.left = Length.Percent(50);
            bagPointer.style.marginLeft = pointer.x;
            bagPointer.style.bottom = pointer.y;
        }
    }
}
