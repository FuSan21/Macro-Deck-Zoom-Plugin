using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace FuSan21.MacroDeck.Zoom.Uia
{
    /// <summary>
    /// A cached view over Zoom's UI Automation controls.
    ///
    /// Zoom exposes no usable AutomationIds — the ids it does report change with every
    /// window instance — so controls are found by a substring of their name. The substring
    /// used is the keyboard accelerator Zoom embeds in each label ("Alt+A", "Alt+V"),
    /// because that token is identical in the full meeting window and the floating view,
    /// and the letters do not change with the display language. Matching the visible words
    /// instead, as the older reference projects do, breaks on both counts.
    ///
    /// Elements are cached because Zoom's toolbar auto-hides: once the toolbar disappears
    /// its buttons lose their names and can no longer be found, but an element captured
    /// while it was visible stays alive and invokable.
    /// </summary>
    internal sealed class UiaControlSurface : IDisposable
    {
        private readonly string[] _windowClasses;
        private readonly UIA3Automation _automation = new UIA3Automation();
        private readonly Dictionary<string, AutomationElement> _cache = new Dictionary<string, AutomationElement>();

        private readonly Dictionary<string, Regex> _tokenPatterns = new Dictionary<string, Regex>();

        private List<AutomationElement> _roots = new List<AutomationElement>();
        private List<IntPtr> _rootHandles = new List<IntPtr>();
        private bool _hasMeetingWindow;

        /// <summary>
        /// Matches an accelerator as a whole token rather than as a substring.
        ///
        /// This matters because Zoom's accelerators nest: "Alt+Shift+S" begins with the
        /// characters of "Alt+S". During a share the toolbar carries both
        /// "New share (Alt+Shift+S)" and "Stop share (Alt+S)", and the former comes first
        /// in the tree — so a substring match would start another share when asked to stop
        /// one. Requiring a word boundary after the token rules that out.
        /// </summary>
        private Regex PatternFor(string token)
        {
            if (!_tokenPatterns.TryGetValue(token, out var pattern))
            {
                pattern = new Regex(Regex.Escape(token) + @"(?![0-9A-Za-z+])",
                    RegexOptions.IgnoreCase | RegexOptions.Compiled);
                _tokenPatterns[token] = pattern;
            }

            return pattern;
        }

        /// <param name="windowClasses">
        /// Window class fragments to search, in priority order. Zoom shows either the full
        /// meeting window or the floating view, never both.
        /// </param>
        public UiaControlSurface(params string[] windowClasses)
        {
            _windowClasses = windowClasses;
        }

        /// <summary>
        /// True when a meeting window is on screen.
        ///
        /// Deliberately NOT "any search root exists". The meeting toolbar is also a root, and
        /// it outlives the meeting: leaving a call leaves an empty toolbar window behind, so
        /// counting it here reports a meeting that ended. Only the meeting windows proper —
        /// which Zoom hides the moment a call ends — answer this question.
        /// </summary>
        public bool HasWindow => _hasMeetingWindow;

        /// <summary>Re-resolves the root windows. Cheap enough to call on a poll tick.</summary>
        public void Refresh()
        {
            var handles = new List<IntPtr>();

            void Add(List<IntPtr> found)
            {
                foreach (var handle in found)
                {
                    if (!handles.Contains(handle))
                    {
                        handles.Add(handle);
                    }
                }
            }

            // The meeting toolbar first: it is the only surface Zoom lets us actually drive,
            // and it survives hidden while the floating view is showing. Searching it first
            // means invokes land on the control that works.
            Add(NativeMethods.FindChildWindows(ZoomControls.FullWindowClass, ZoomControls.ControlPanelClass));

            // The meeting window itself, visible or not, because the recording indicator
            // exists only there — not on the floating view, not on the share toolbar, not
            // even on the meeting toolbar beside the Record button.
            Add(NativeMethods.FindTopLevelWindows(ZoomControls.FullWindowClass));

            // Only these count as evidence of a meeting. The two above outlive the call, so
            // counting them would report a meeting that has ended.
            var meetingWindows = 0;
            foreach (var windowClass in _windowClasses)
            {
                var found = NativeMethods.FindVisibleTopLevelWindows(windowClass);
                meetingWindows += found.Count;
                Add(found);
            }

            _hasMeetingWindow = meetingWindows > 0;

            // Only rebuild when the window set actually changed — otherwise cached
            // elements stay valid, which is what lets control survive the toolbar hiding.
            if (handles.Count == _rootHandles.Count && !handles.Except(_rootHandles).Any())
            {
                return;
            }

            _rootHandles = handles;
            _cache.Clear();
            _roots = new List<AutomationElement>();

            foreach (var handle in handles)
            {
                try
                {
                    var root = _automation.FromHandle(handle);
                    if (root != null)
                    {
                        _roots.Add(root);
                    }
                }
                catch (Exception ex)
                {
                    PluginInstance.Logger.Trace("Could not attach to window {0}: {1}", handle, ex.Message);
                }
            }
        }

        /// <summary>
        /// Finds a control whose name contains <paramref name="token"/>, preferring the
        /// cached element while it is still alive.
        /// </summary>
        public AutomationElement Find(string token)
        {
            if (_cache.TryGetValue(token, out var cached) && IsAlive(cached))
            {
                return cached;
            }

            _cache.Remove(token);

            foreach (var root in _roots)
            {
                var hit = Search(root, PatternFor(token), 0, 14);
                if (hit != null)
                {
                    _cache[token] = hit;
                    return hit;
                }
            }

            return null;
        }

        /// <summary>
        /// The current label of a control, which is where Zoom encodes the local user's
        /// state. Uses the same cache as <see cref="Invoke"/>, so a control captured while
        /// the toolbar was visible keeps reporting its label after the toolbar hides.
        /// </summary>
        public string ReadName(string token)
        {
            var element = Find(token);
            if (element == null)
            {
                return null;
            }

            var name = Safe(() => element.Name);
            if (string.IsNullOrEmpty(name))
            {
                _cache.Remove(token);
            }

            return name;
        }

        /// <summary>
        /// True when a currently-visible element's name matches, searched fresh every time.
        ///
        /// Deliberately not cached. Zoom does not destroy its recording indicator when a
        /// recording stops — it keeps the element and hides it, so a cached reference stays
        /// "alive" by any property check and goes on reporting the name it had while
        /// recording. Only a fresh search that also rejects off-screen elements reflects
        /// reality.
        ///
        /// Measured at ~9 ms per window for a full walk, and under 1 ms when a match is
        /// found early, since the search short-circuits. The expensive case is therefore the
        /// common one — no recording means no match and no early exit — but at a 750 ms poll
        /// that is around 1% of a core, which is worth paying for a state that is otherwise
        /// simply wrong.
        /// </summary>
        public bool AnyVisibleNameMatches(Regex pattern)
        {
            foreach (var root in _roots)
            {
                if (SearchVisible(root, pattern, 0, 18))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool SearchVisible(AutomationElement element, Regex pattern, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return false;
            }

            var name = Safe(() => element.Name);
            if (!string.IsNullOrEmpty(name) && pattern.IsMatch(name))
            {
                var offscreen = true;
                try { offscreen = element.Properties.IsOffscreen.Value; } catch { offscreen = false; }
                if (!offscreen)
                {
                    return true;
                }
            }

            foreach (var child in Children(element))
            {
                if (SearchVisible(child, pattern, depth + 1, maxDepth))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Activates a control found by exact name within the current roots. Used where Zoom
        /// exposes no accelerator to match on.
        /// </summary>
        public bool InvokeExact(string[] names, string description)
        {
            foreach (var root in _roots)
            {
                var hit = SearchExact(root, names, 0, 18);
                if (hit != null && Activate(hit, description))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Activates a control by exact name inside a window of the given class, which need
        /// not be one of this surface's roots. Zoom puts some menus in their own top-level
        /// windows, so they are unreachable from the meeting window's tree.
        /// </summary>
        public bool InvokeExactInWindowClass(string windowClass, string[] names, string description)
        {
            var hit = FindExactInWindowClass(windowClass, names);
            return hit != null && Activate(hit, description);
        }

        /// <summary>
        /// Activates the control carrying <paramref name="token"/> inside a window of the
        /// given class, without clicking. Used for surfaces that are not search roots, such
        /// as the reactions palette. Matching the accelerator keeps this
        /// language-independent, unlike the exact-name variants.
        /// </summary>
        public bool ActivateTokenInWindowClass(string windowClass, string token, string description)
        {
            foreach (var handle in NativeMethods.FindVisibleTopLevelWindows(windowClass))
            {
                try
                {
                    var root = _automation.FromHandle(handle);
                    if (root == null)
                    {
                        continue;
                    }

                    var hit = Search(root, PatternFor(token), 0, 18);
                    if (hit != null && Activate(hit, description))
                    {
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    PluginInstance.Logger.Trace("Search in '{0}' failed: {1}", windowClass, ex.Message);
                }
            }

            return false;
        }

        /// <summary>
        /// Activates a control whose name starts with one of <paramref name="prefixes"/>,
        /// inside a window of the given class.
        ///
        /// Prefix rather than exact, because Zoom appends a usage hint to these labels: the
        /// raised-hand chip is called "Lower hand Press F6 to return to the meeting
        /// controls".
        ///
        /// Scoped to one window class rather than searched across the roots, because an
        /// active feedback also paints a badge on the sender's video tile carrying the bare
        /// label — an active "Yes" puts a "Yes" button in the meeting window, the video
        /// container and the render surface. A roots-wide prefix search finds one of those
        /// decoys long before the real chip.
        ///
        /// Enumerated as top level, not as a child of the meeting window. Zoom's chip is an
        /// owned popup: GetParent reports the meeting window, which makes it look like a
        /// child, but it carries no WS_CHILD style so EnumChildWindows never yields it.
        /// EnumWindows does.
        /// </summary>
        public bool ActivatePrefixInWindowClass(string windowClass, string[] prefixes, string description)
        {
            foreach (var handle in NativeMethods.FindTopLevelWindows(windowClass))
            {
                try
                {
                    var root = _automation.FromHandle(handle);
                    if (root == null)
                    {
                        continue;
                    }

                    foreach (var prefix in prefixes)
                    {
                        var hit = SearchByNamePrefix(root, prefix, 0, 18);
                        if (hit != null && Activate(hit, description))
                        {
                            return true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    PluginInstance.Logger.Trace("Search in '{0}' failed: {1}", windowClass, ex.Message);
                }
            }

            return false;
        }

        public bool ClickTokenInWindowClass(string windowClass, string token, string description)
        {
            foreach (var handle in NativeMethods.FindVisibleTopLevelWindows(windowClass))
            {
                try
                {
                    var root = _automation.FromHandle(handle);
                    if (root == null)
                    {
                        continue;
                    }

                    var hit = Search(root, PatternFor(token), 0, 18);
                    if (hit != null)
                    {
                        return Click(hit, description);
                    }
                }
                catch (Exception ex)
                {
                    PluginInstance.Logger.Trace("Search in '{0}' failed: {1}", windowClass, ex.Message);
                }
            }

            return false;
        }

        private AutomationElement FindExactInWindowClass(string windowClass, string[] names)
        {
            foreach (var handle in NativeMethods.FindVisibleTopLevelWindows(windowClass))
            {
                try
                {
                    var root = _automation.FromHandle(handle);
                    if (root == null)
                    {
                        continue;
                    }

                    var hit = SearchExact(root, names, 0, 18);
                    if (hit != null)
                    {
                        return hit;
                    }
                }
                catch (Exception ex)
                {
                    PluginInstance.Logger.Trace("Search in '{0}' failed: {1}", windowClass, ex.Message);
                }
            }

            return null;
        }

        /// <summary>
        /// Exact name match, deliberately not a substring match. Zoom's toolbar carries
        /// "Record", "Record options" and a "Record row 2, column 2 …" entry in the More
        /// panel; a substring match picks whichever comes first in tree order, which is how
        /// an early version activated the More panel entry instead of the button.
        /// </summary>
        private static AutomationElement SearchExact(AutomationElement element, string[] names, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return null;
            }

            var name = Safe(() => element.Name);
            if (!string.IsNullOrEmpty(name))
            {
                foreach (var candidate in names)
                {
                    if (string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase))
                    {
                        return element;
                    }
                }
            }

            foreach (var child in Children(element))
            {
                var hit = SearchExact(child, names, depth + 1, maxDepth);
                if (hit != null)
                {
                    return hit;
                }
            }

            return null;
        }

        public bool Invoke(string token, string description)
        {
            var element = Find(token);
            if (element == null)
            {
                // Zoom's toolbar is user-configurable. Anything moved into the overflow
                // ("More meeting controls") is absent from the automation tree entirely
                // until that menu is opened, so it cannot be found or driven — which is
                // indistinguishable from not being in a meeting unless we say so.
                PluginInstance.Logger.Warning(
                    "'{0}' not found on Zoom's toolbar. Either you are not in a meeting, the control " +
                    "is not shown in this Zoom view, or it has been moved into the \"More\" menu — " +
                    "pin it to the toolbar, or enable the keyboard shortcut fallback.",
                    description);
                return false;
            }

            // Activate rather than Invoke directly: Zoom advertises the Invoke pattern on
            // controls whose Invoke throws, and the legacy default action drives several of
            // them.
            if (Activate(element, description))
            {
                return true;
            }

            _cache.Remove(token);
            return false;
        }

        /// <summary>
        /// Activates the "More" panel entry whose label starts with one of
        /// <paramref name="itemNames"/>, for a control the user has not pinned.
        ///
        /// The panel is Zoom's toolbar customisation surface — its entries are TabItems
        /// listed as "not pinned" — but activating one still performs the action, and Zoom
        /// then promotes it onto the toolbar for as long as it stays active.
        ///
        /// The panel is never opened. Zoom keeps these entries in its tree whether or not it
        /// is on screen, and they activate either way, so opening it would only flash the
        /// panel at the user. If Zoom has not created the panel window yet there is nothing
        /// to find, and the caller reports that rather than forcing it open.
        ///
        /// Every candidate is tried, not just the first. Prefix matching turns up decoys
        /// that share an entry's opening words — "Share" also matches the meeting window's
        /// "Share Content" panes — and giving up on the first that refuses to activate
        /// abandons the real entry sitting behind it.
        /// </summary>
        public bool ActivateFromOverflow(string[] itemNames, string description)
        {
            foreach (var item in OverflowCandidates(itemNames))
            {
                if (Activate(item, description))
                {
                    PluginInstance.Logger.Info("Activated '{0}' from Zoom's \"More\" panel", description);
                    return true;
                }
            }

            PluginInstance.Logger.Warning("'{0}' was not found in Zoom's \"More\" panel", description);
            return false;
        }

        /// <summary>
        /// Entries matching any of <paramref name="itemNames"/> in Zoom's "More" panel.
        ///
        /// The panel's own window is searched as well as the meeting windows. Zoom draws it
        /// into a separate top-level window, and while the meeting window is showing it
        /// happens to be reachable from that tree, the floating view leaves the panel
        /// stranded outside every root — the panel opens and nothing can be found in it.
        /// </summary>
        private IEnumerable<AutomationElement> OverflowCandidates(string[] itemNames)
        {
            var roots = new List<AutomationElement>();

            // The panel comes first, because it is the thing that was just opened and the
            // names being matched are prefixes. "Record" happens to be unique, but "Share"
            // also matches "Share Content", "Share option" and the inert "Share (Alt+S)" on
            // the floating view — searching the meeting windows first hands back one of
            // those and the real entry is never reached.
            //
            // Visibility is not required. Zoom reports this window as not visible even while
            // its panel is on screen and being used, so a visible-only lookup never returns
            // it and the panel goes unsearched entirely. Its entries activate regardless.
            foreach (var handle in NativeMethods.FindTopLevelWindows(ZoomControls.OverflowPanelClass))
            {
                AutomationElement panel = null;
                try { panel = _automation.FromHandle(handle); }
                catch (Exception ex) { PluginInstance.Logger.Trace("Could not attach to the More panel: {0}", ex.Message); }

                if (panel != null)
                {
                    roots.Add(panel);
                }
            }

            roots.AddRange(_roots);

            foreach (var root in roots)
            {
                foreach (var itemName in itemNames)
                {
                    var item = SearchByNamePrefix(root, itemName, 0, 18);
                    if (item != null)
                    {
                        yield return item;
                    }
                }
            }
        }

        /// <summary>
        /// Activates an element, trying Invoke first and falling back to the legacy default
        /// action.
        ///
        /// SelectionItem.Select() is deliberately never used. Overflow entries are TabItems
        /// that support only SelectionItem, and Select reports success while merely
        /// highlighting the entry — the action never happens. DoDefaultAction goes through
        /// the same handler a real mouse click would.
        /// </summary>
        private static bool Activate(AutomationElement element, string description)
        {
            try
            {
                if (element.Patterns.Invoke.IsSupported)
                {
                    element.Patterns.Invoke.Pattern.Invoke();
                    return true;
                }
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Trace("Invoke of '{0}' failed: {1}", description, ex.Message);
            }

            try
            {
                element.Patterns.LegacyIAccessible.Pattern.DoDefaultAction();
                return true;
            }
            catch (Exception ex)
            {
                // Traced, not logged as an error. Activation is attempted against several
                // candidates in turn — prefix matches turn up decoys such as the inert
                // "Share (Alt+S)" on the floating view — so one refusing says nothing about
                // the outcome. Callers report the real failure once every candidate is spent.
                PluginInstance.Logger.Trace("Could not activate '{0}': {1}", description, ex.Message);
            }

            return false;
        }

        /// <summary>
        /// Clicks a control for real.
        ///
        /// Not a fallback — stopping a share is the single control that uses this. The share
        /// toolbar is exposed to screen readers for reading only: its buttons are present and
        /// correctly named, and every programmatic route throws. A real click bypasses
        /// accessibility and goes through Zoom's own hit-testing, which is complete. Posted
        /// mouse messages are ignored, so the pointer genuinely has to move; it is put
        /// straight back afterwards.
        ///
        /// Everything else is driven programmatically, because a click lands on whatever is
        /// topmost and can hit the wrong thing when a window covers the control.
        /// </summary>
        private static bool Click(AutomationElement element, string description)
        {
            try
            {
                var rect = element.BoundingRectangle;
                if (rect.Width <= 0 || rect.Height <= 0)
                {
                    PluginInstance.Logger.Warning("Could not activate '{0}': it has no clickable area", description);
                    return false;
                }

                NativeMethods.PreservingCursor(() => element.Click());
                PluginInstance.Logger.Trace("Activated '{0}' by clicking it", description);
                return true;
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Could not activate '{0}': {1}", description, ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Whether an element is the sort of thing that can carry out an action.
        ///
        /// Prefix matching otherwise picks up containers: the meeting window holds five
        /// panes named "Share Content", and they match "Share" before the "More" panel's
        /// entry is ever reached. Worse, activating one succeeds without doing anything, so
        /// the attempt is reported as a success and no further candidate is tried.
        /// </summary>
        private static bool IsActionable(AutomationElement element)
        {
            var type = Safe(() => element.Properties.ControlType.Value.ToString());
            return type == "Button" || type == "MenuItem" || type == "TabItem" || type == "ListItem";
        }

        private static AutomationElement SearchByNamePrefix(AutomationElement element, string prefix, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return null;
            }

            var name = Safe(() => element.Name);
            if (!string.IsNullOrEmpty(name) && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                IsActionable(element))
            {
                return element;
            }

            foreach (var child in Children(element))
            {
                var hit = SearchByNamePrefix(child, prefix, depth + 1, maxDepth);
                if (hit != null)
                {
                    return hit;
                }
            }

            return null;
        }

        /// <summary>
        /// Whether a cached element still refers to a live control.
        ///
        /// This reads a property that throws once the control is gone, rather than
        /// ValueOrDefault, which swallows that exception and hands back a default — a
        /// destroyed element would then look alive forever and keep reporting the name it
        /// had when it died.
        ///
        /// Note this is best-effort, not a guarantee. Zoom's provider will happily answer a
        /// ControlType read on an element it has already destroyed, so a dead reference can
        /// still pass this check. Anything whose *presence* carries meaning must therefore
        /// be searched fresh rather than cached — see AnyVisibleNameMatches. This check only
        /// helps for elements the provider does properly invalidate.
        /// </summary>
        private static bool IsAlive(AutomationElement element)
        {
            try
            {
                _ = element.Properties.ControlType.Value;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static AutomationElement Search(AutomationElement element, Regex pattern, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return null;
            }

            var name = Safe(() => element.Name);
            if (!string.IsNullOrEmpty(name) && pattern.IsMatch(name))
            {
                return element;
            }

            foreach (var child in Children(element))
            {
                var hit = Search(child, pattern, depth + 1, maxDepth);
                if (hit != null)
                {
                    return hit;
                }
            }

            return null;
        }

        private static AutomationElement[] Children(AutomationElement element)
        {
            try
            {
                return element.FindAllChildren();
            }
            catch
            {
                return Array.Empty<AutomationElement>();
            }
        }

        /// <summary>
        /// Reads a property without letting a single failure discard the element. Fetching
        /// several properties inside one try means one throwing property hides the whole
        /// subtree, which silently loses real controls.
        /// </summary>
        private static string Safe(Func<string> read)
        {
            try
            {
                return read() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        public void Dispose()
        {
            _hasMeetingWindow = false;
            _cache.Clear();
            _roots.Clear();
            try { _automation.Dispose(); } catch { }
        }
    }
}
