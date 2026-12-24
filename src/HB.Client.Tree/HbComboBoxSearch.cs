using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HB.Client.Tree
{
    internal static class HbComboBoxSearch
    {
        private const int CbSetEditSel = 0x0142;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private sealed class State
        {
            public bool Suppress;
            public int LastValidIndex = -1;
            public bool AllowFreeText;
            public List<object>? FullItems;
        }

        private static readonly ConditionalWeakTable<ComboBox, State> States = new();

        public static bool IsHiddenValue(string? value) =>
            !string.IsNullOrEmpty(value) && value[0] == '.';

        public static void Attach(ComboBox combo, bool allowFreeText = false)
        {
            if (States.TryGetValue(combo, out _))
            {
                return;
            }

            var state = new State
            {
                AllowFreeText = allowFreeText,
                LastValidIndex = combo.SelectedIndex
            };
            States.Add(combo, state);

            combo.DropDownStyle = ComboBoxStyle.DropDown;
            // Keep native autocomplete off: it replaces the typed text with the first
            // matching item and prevents typing further characters. Search is handled
            // below, keeping the typed text intact and selecting the matching item.
            combo.AutoCompleteCustomSource = new AutoCompleteStringCollection();
            combo.AutoCompleteSource = AutoCompleteSource.CustomSource;
            combo.AutoCompleteMode = AutoCompleteMode.SuggestAppend;

            combo.SelectedIndexChanged += (_, _) =>
            {
                if (state.Suppress || combo.SelectedIndex < 0)
                {
                    return;
                }

                if (state.FullItems is not null)
                {
                    var selected = combo.Items[combo.SelectedIndex];
                    var fullIndex = selected is null ? -1 : state.FullItems.IndexOf(selected);
                    if (fullIndex >= 0)
                    {
                        state.LastValidIndex = fullIndex;
                    }
                }
                else
                {
                    state.LastValidIndex = combo.SelectedIndex;
                }
            };
            combo.TextChanged += (_, _) => UpdateFromText(combo, state);
            combo.Leave += (_, _) => NormalizeOnLeave(combo, state);
        }

        internal static int FindContains(ComboBox combo, string term)
        {
            if (string.IsNullOrEmpty(term))
            {
                return -1;
            }

            var contains = -1;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                var text = combo.GetItemText(combo.Items[i]);
                if (string.IsNullOrEmpty(text)
                    || text.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) < 0)
                {
                    continue;
                }

                if (text.StartsWith(term, StringComparison.CurrentCultureIgnoreCase))
                {
                    return i;
                }

                if (contains < 0)
                {
                    contains = i;
                }
            }

            return contains;
        }

        private static int FindExact(ComboBox combo, string text)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (string.Equals(combo.GetItemText(combo.Items[i]), text, StringComparison.CurrentCultureIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        private static void UpdateFromText(ComboBox combo, State state)
        {
            if (state.Suppress)
            {
                return;
            }

            var text = combo.Text ?? string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                RestoreFullItems(combo, state);
                SetSelection(combo, state, -1, string.Empty);
                return;
            }

            if (state.FullItems is null
                && combo.SelectedItem is not null
                && string.Equals(combo.GetItemText(combo.SelectedItem), text, StringComparison.Ordinal))
            {
                return;
            }

            if (state.FullItems is null)
            {
                state.FullItems = combo.Items.Cast<object>().ToList();
            }

            var matches = MatchingItems(combo, state.FullItems, text);
            state.Suppress = true;
            try
            {
                combo.BeginUpdate();
                try
                {
                    combo.Items.Clear();
                    if (matches.Count > 0)
                    {
                        combo.Items.AddRange(matches.ToArray());
                    }
                }
                finally
                {
                    combo.EndUpdate();
                }

                if (matches.Count == 0)
                {
                    combo.DroppedDown = false;
                    combo.SelectedIndex = -1;
                    if (!string.Equals(combo.Text, text, StringComparison.Ordinal))
                    {
                        combo.Text = text;
                    }
                    SetCaretToEnd(combo, text.Length);
                    return;
                }

                combo.SelectedIndex = 0;
                state.LastValidIndex = state.FullItems.IndexOf(matches[0]);
                if (combo.Focused && combo.IsHandleCreated)
                {
                    combo.DroppedDown = true;
                }
                if (!string.Equals(combo.Text, text, StringComparison.Ordinal))
                {
                    combo.Text = text;
                }
                SetCaretToEnd(combo, text.Length);
            }
            finally
            {
                state.Suppress = false;
            }
        }

        private static List<object> MatchingItems(ComboBox combo, IReadOnlyList<object> items, string term)
        {
            var startsWith = new List<object>();
            var contains = new List<object>();
            foreach (var item in items)
            {
                var display = combo.GetItemText(item) ?? string.Empty;
                if (display.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) < 0)
                {
                    continue;
                }

                if (display.StartsWith(term, StringComparison.CurrentCultureIgnoreCase))
                {
                    startsWith.Add(item);
                }
                else
                {
                    contains.Add(item);
                }
            }

            startsWith.AddRange(contains);
            return startsWith;
        }

        private static void RestoreFullItems(ComboBox combo, State state)
        {
            if (state.FullItems is null)
            {
                return;
            }

            var fullItems = state.FullItems;
            var text = combo.Text ?? string.Empty;
            var selectedItem = combo.SelectedItem;
            state.FullItems = null;
            state.Suppress = true;
            try
            {
                if (combo.DroppedDown)
                {
                    combo.DroppedDown = false;
                }
                combo.BeginUpdate();
                try
                {
                    combo.Items.Clear();
                    combo.Items.AddRange(fullItems.ToArray());
                }
                finally
                {
                    combo.EndUpdate();
                }

                var selectedIndex = selectedItem is null ? -1 : fullItems.IndexOf(selectedItem);
                combo.SelectedIndex = selectedIndex;
                if (!string.Equals(combo.Text, text, StringComparison.Ordinal))
                {
                    combo.Text = text;
                }
            }
            finally
            {
                state.Suppress = false;
            }
        }

        private static void SetCaretToEnd(ComboBox combo, int position)
        {
            if (!combo.IsHandleCreated)
            {
                return;
            }

            var index = Math.Min(Math.Max(position, 0), 0xFFFF);
            var range = (IntPtr)((index << 16) | index);
            SendMessage(combo.Handle, CbSetEditSel, IntPtr.Zero, range);
        }

        private static void NormalizeOnLeave(ComboBox combo, State state)
        {
            if (state.Suppress)
            {
                return;
            }

            RestoreFullItems(combo, state);
            var text = combo.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                if (!state.AllowFreeText && combo.Items.Count > 0)
                {
                    var fallback = ValidFallback(combo, state);
                    SetSelection(combo, state, fallback, combo.GetItemText(combo.Items[fallback]) ?? string.Empty);
                }
                return;
            }

            if (combo.SelectedIndex >= 0
                && string.Equals(combo.GetItemText(combo.SelectedItem), text, StringComparison.Ordinal))
            {
                return;
            }

            var exact = FindExact(combo, text);
            if (exact >= 0)
            {
                SetSelection(combo, state, exact, combo.GetItemText(combo.Items[exact]) ?? string.Empty);
                return;
            }

            var match = FindContains(combo, text);
            if (match >= 0)
            {
                SetSelection(combo, state, match, combo.GetItemText(combo.Items[match]) ?? string.Empty);
                return;
            }

            if (state.AllowFreeText)
            {
                SetSelection(combo, state, -1, text);
                return;
            }

            var fallbackIndex = ValidFallback(combo, state);
            SetSelection(combo, state, fallbackIndex,
                fallbackIndex >= 0 ? combo.GetItemText(combo.Items[fallbackIndex]) ?? string.Empty : string.Empty);
        }

        private static int ValidFallback(ComboBox combo, State state) =>
            state.LastValidIndex >= 0 && state.LastValidIndex < combo.Items.Count
                ? state.LastValidIndex
                : combo.Items.Count > 0 ? 0 : -1;

        private static void SetSelection(ComboBox combo, State state, int index, string? text)
        {
            text ??= string.Empty;
            state.Suppress = true;
            try
            {
                if (combo.SelectedIndex != index)
                {
                    combo.SelectedIndex = index;
                }
                if (!string.Equals(combo.Text, text, StringComparison.Ordinal))
                {
                    combo.Text = text;
                }
                SetCaretToEnd(combo, text.Length);
                if (index >= 0)
                {
                    state.LastValidIndex = index;
                }
            }
            finally
            {
                state.Suppress = false;
            }
        }
    }
}
