using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.VR.UI.Tablet;

namespace ProcSense.VR.Interaction
{
    /// <summary>
    /// Where an action is done (owner's request after the Quest test of 29 Nov 2026: "I only sit in front of the stand and press buttons; I want to move around and do the work where it happens").
    /// The stand screen keeps its own work (orders, samples, medicines, results, letting time pass); every other action is done at the person or thing that carries it in the interaction
    /// catalogue (content/ui/interactions.json): walk there, pull the trigger on them, press the button in their window. The ward checklist, which no nurse in the bay carries, is ticked on the
    /// board on the wall. One rule for the guidance, the hint, the training board, the windows, the stand screen and the QA run.
    /// </summary>
    public sealed class StepPlace
    {
        public enum Kind { None, Stand, Entity, WardBoard }

        /// <summary>The tablet tabs that are the stand screen's own work.</summary>
        public static readonly HashSet<string> StandTabs = new HashSet<string>(StringComparer.Ordinal) { "orders", "results", "treat" };

        public Kind Where = Kind.None;
        /// <summary>The kinds of person or thing that carry the action and are in the game (the nearest is the one to walk to), for <see cref="Kind.Entity"/>.</summary>
        public List<string> EntityTypes = new List<string>();
        public CatalogueEntry Entry;
        public TabletTab Tab;
        public TabletEntry TabletEntry;
        public bool HasForm;
        /// <summary>The button's words (without "(tablet)" and the dots).</summary>
        public string Button = "";
        /// <summary>The tablet tab id the action belongs to ("admission", "orders" …), for the part of the work it is.</summary>
        public string TabId = "";

        public static bool IsWardBoardVerb(string verb) => verb == "tick_ward_item" || verb == "sign_ward_checklist";

        /// <summary>The catalogue entry for an action: the one with this verb whose fixed parameters all agree, the most specific first.</summary>
        public static CatalogueEntry EntryFor(string verb, IReadOnlyDictionary<string, string> p, InteractionCatalogue catalogue) =>
            catalogue == null ? null : catalogue.Entries.Values.Where(e => e.Verb == verb && e.Params.All(kv => p != null && p.TryGetValue(kv.Key, out var v) && string.Equals(v, kv.Value, StringComparison.OrdinalIgnoreCase)))
                                                       .OrderByDescending(e => e.Params.Count).FirstOrDefault();

        /// <summary>The kinds of person or thing whose window lists this entry.</summary>
        public static List<string> Carriers(CatalogueEntry entry, InteractionCatalogue catalogue) =>
            entry == null || catalogue == null ? new List<string>() : catalogue.Entities.Values.Where(e => e.Groups.Any(g => g.Entries.Contains(entry.Id))).Select(e => e.Id).ToList();

        /// <param name="present">True for a kind of person or thing that is in the game now (an <see cref="Interactable"/> of that type).</param>
        public static StepPlace For(string verb, IReadOnlyDictionary<string, string> p, InteractionCatalogue catalogue, TabletLayout layout, Func<string, bool> present, Func<bool> wardBoard = null)
        {
            var place = new StepPlace();
            if (string.IsNullOrEmpty(verb)) return place;
            p = p ?? new Dictionary<string, string>();
            var at = layout?.Locate(verb, p);
            place.Tab = at?.Tab; place.TabletEntry = at?.Entry;
            place.Entry = EntryFor(verb, p, catalogue);
            place.TabId = place.Entry?.Tab ?? at?.Tab.Id ?? "";
            place.HasForm = at != null ? at.Value.Entry.IsForm : place.Entry != null && place.Entry.HasForm;
            place.Button = Clean(at != null ? at.Value.Entry.Label : place.Entry?.Label ?? "");
            bool standWork = StandTabs.Contains(place.TabId) || (at != null && StandTabs.Contains(at.Value.Tab.Id)) || place.Entry == null;
            if (!standWork)
            {
                place.EntityTypes = Carriers(place.Entry, catalogue).Where(t => present == null || present(t)).ToList();
                if (place.EntityTypes.Count > 0) { place.Where = Kind.Entity; place.Button = Clean(place.Entry.Label); return place; }
                if (IsWardBoardVerb(verb) && (wardBoard == null || wardBoard())) { place.Where = Kind.WardBoard; place.Button = Clean(place.Entry.Label); return place; }
            }
            place.Where = at != null ? Kind.Stand : Kind.None;
            return place;
        }

        /// <summary>The same with the game's catalogue, the stand screen's layout and the people and things in the loaded rooms.</summary>
        public static StepPlace InGame(string verb, IReadOnlyDictionary<string, string> p)
        {
            InteractionCatalogue cat = null; TabletLayout layout = null;
            try { cat = InteractionCatalogue.Current; } catch (Exception) { }
            try { layout = ProcSense.VR.Views.TabletView.Layout; } catch (Exception) { }
            return For(verb, p, cat, layout, Present, WardBoardPresent);
        }

        /// <summary>True when the ward checklist board is up in the bay (the clinical station makes it for each case).</summary>
        public static bool WardBoardPresent() => UnityEngine.Object.FindAnyObjectByType<ProcSense.VR.UI.Checklist.WardChecklistPanel>() != null;

        /// <summary>True when a person or thing of this kind is in the game and can be seen (an empty spot such as "Porter spot" cannot be pointed at).</summary>
        public static bool Present(string type) => Interactable.All.Any(i => i != null && i.isActiveAndEnabled && i.EntityType == type && InteractableSelector.Bounds(i, out _));

        public static string Clean(string label) => System.Text.RegularExpressions.Regex.Replace(label ?? "", @"\s*\((tablet|on the tablet)\)", "").TrimEnd('.', '…', ' ');

        /// <summary>Where it is done, in words: "the stand screen", "the patient", "the ward checklist board".</summary>
        public string WhereWords(Func<string, string> who) =>
            Where == Kind.Stand ? "the stand screen" : Where == Kind.WardBoard ? "the ward checklist board" : Where == Kind.Entity ? who(EntityTypes[0]) : "";
    }
}
