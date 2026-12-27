using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // A PC case on the shopping list: whether the graphics card and the cooler fit into it.
    static partial class Ad
    {
        static Found Box(string s, PartList p)
        {
            var c = p.CaseIn(Regex.Replace(s, @"\b(?:PC )?(?:case|chassis|gabinete|torre|mid[- ]?tower|full[- ]?tower|ATX)\b", " ", I)); if (c != null) return new Found { Key = "case", Name = c.Name, Text = c.Name + " PC case", Case = c, Mm = c.Card };
            return Has(s, @"\bPC case\b|\bcomputer case\b|\bmid[- ]?tower\b|\bfull[- ]?tower\b|\bgabinete\b|\btorre (?:ATX|media)\b") && !Has(s, @"\bphone|laptop|\bfan\b") ? new Found { Key = "case", Name = L.T("Case"), Text = "PC case" } : null;
        }
    }

    partial class Adviser
    {
        // How long the longest cards of this kind are, about: the more watts, the more metal. The shop's page has the exact length.
        internal static int Longest(Card c) { return c == null || c.Slot ? 200 : c.W <= 130 ? 250 : c.W <= 180 ? 270 : c.W <= 250 ? 310 : c.W <= 300 ? 335 : 360; }
        internal static int Shortest(Card c) { return c == null || c.Slot ? 145 : c.W <= 130 ? 170 : c.W <= 180 ? 200 : c.W <= 250 ? 240 : c.W <= 300 ? 270 : 300; }

        Offer ForCase(Found x, Plan n)
        {
            if (Fixed) return No(x, L.T("In a laptop, an all-in-one or a mini PC the parts can't move to another case."));
            var o = Brand != null || Small ? Say(x, Sev.Warn, "Look up your model first", L.T("The board and the power supply of many brand PCs have a shape of their own and don't go into a normal case.")) : Say(x, Sev.Good, "Fits a normal board", L.T("A new case changes nothing about the speed. It can be quieter and cooler, and have room for bigger parts."));
            if (x.Case == null) o.Check.Add(L.T("This case isn't in the list. Its page says how long a graphics card and how tall a cooler it takes.")); else Room(o.Check, x.Case, n);
            o.Check.Add(L.T("Look at which boards it takes: ATX, Micro ATX or Mini-ITX.")); o.Gain = ""; return o;
        }

        void Room(List<string> l, CaseModel c, Plan n) { if (c.Card > 0) l.Add(L.F("It has room for a graphics card of {0} mm.", c.Card)); if (c.Cooler > 0) l.Add(L.F("It has room for a cooler of {0} mm.", c.Cooler)); }

        // The case on the list with the card and the cooler that are on it, or that are in the PC now.
        internal void InTheCase(List<Finding> r, List<Found> l, Plan n)
        {
            var x = l.FirstOrDefault(q => q.Key == "case" && q.Case != null); int card = x != null ? x.Case.Card : CardRoom, cool = x != null ? x.Case.Cooler : CoolerRoom; if (Fixed) return; string where = x != null ? x.Case.Name : L.T("Your case");
            if (card > 0 && (x != null || n.NewCard != null) && n.Card != null)
            {
                int most = Longest(n.Card), least = Shortest(n.Card); Sev s = card >= most ? Sev.Good : card >= least ? Sev.Info : Sev.Bad; string room = L.F("{0} has room for {1} mm.", where, card) + " ";
                r.Add(new Finding(s, "Fit", L.T(s == Sev.Good ? "The graphics card fits into the case" : s == Sev.Info ? "Take a graphics card that's short enough" : "The graphics card is too long for the case"), room + L.F(s == Sev.Good ? "Cards like the {0} are at most about {1} mm long." : "Cards like the {0} are {2} to {1} mm long, depending on the maker. The shop's page says it.", n.Card.Name, most, least), null));
            }
            var tall = n.NewCooler; if (cool > 0 && tall != null && tall.Kind == "air" && tall.Mm > 0) r.Add(new Finding(tall.Mm <= cool ? Sev.Good : Sev.Bad, "Fit", L.T(tall.Mm <= cool ? "The cooler fits into the case" : "The cooler is too tall for the case"), L.F("{0} has room for {1} mm.", where, cool) + " " + L.F("The cooler is {0} mm tall.", tall.Mm), null));
        }
    }
}
