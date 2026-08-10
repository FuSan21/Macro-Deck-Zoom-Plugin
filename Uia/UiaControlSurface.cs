using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using System;
using System.Collections.Generic;
using System.Linq;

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

        private List<AutomationElement> _roots = new List<AutomationElement>();
        private List<IntPtr> _rootHandles = new List<IntPtr>();

        /// <param name="windowClasses">
        /// Window class fragments to search, in priority order. Zoom shows either the full
        /// meeting window or the floating view, never both.
        /// </param>
        public UiaControlSurface(params string[] windowClasses)
        {
            _windowClasses = windowClasses;
        }

        /// <summary>True when at least one target window is currently present.</summary>
        public bool HasWindow => _roots.Count > 0;

        /// <summary>Re-resolves the root windows. Cheap enough to call on a poll tick.</summary>
        public void Refresh()
        {
            var handles = new List<IntPtr>();
            foreach (var windowClass in _windowClasses)
            {
                handles.AddRange(NativeMethods.FindVisibleTopLevelWindows(windowClass));
            }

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
                var hit = Search(root, token, 0, 14);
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

            try
            {
                element.Patterns.Invoke.Pattern.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                _cache.Remove(token);
                PluginInstance.Logger.Error("Invoke of '{0}' failed: {1}", description, ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Opens Zoom's "More" panel and activates the entry whose label starts with
        /// <paramref name="itemName"/>, for a control the user has not pinned.
        ///
        /// The panel is Zoom's toolbar customisation surface — its entries are TabItems
        /// listed as "not pinned" — but activating one still performs the action, and Zoom
        /// then promotes it onto the toolbar for as long as it stays active.
        /// </summary>
        public bool ActivateFromOverflow(string overflowToken, string[] itemNames, string description)
        {
            var overflow = FindActionable(overflowToken);
            if (overflow == null)
            {
                PluginInstance.Logger.Warning("Cannot open Zoom's \"More\" panel for '{0}'", description);
                return false;
            }

            if (!Activate(overflow, "More panel"))
            {
                return false;
            }

            // The panel animates in, so the entry is reliably absent on the first look.
            for (var attempt = 0; attempt < 8; attempt++)
            {
                System.Threading.Thread.Sleep(150);

                foreach (var root in _roots)
                {
                    foreach (var itemName in itemNames)
                    {
                        var item = SearchByNamePrefix(root, itemName, 0, 16);
                        if (item == null)
                        {
                            continue;
                        }

                        if (Activate(item, description))
                        {
                            PluginInstance.Logger.Info("Activated '{0}' from Zoom's \"More\" panel", description);
                            return true;
                        }

                        return false;
                    }
                }
            }

            PluginInstance.Logger.Warning("'{0}' was not found in Zoom's \"More\" panel", description);
            return false;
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
                PluginInstance.Logger.Error("Could not activate '{0}': {1}", description, ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Finds a control strictly: the name must match, and the element must be a
        /// button-shaped Button, MenuItem or TabItem.
        ///
        /// Zoom reuses a label for both a toolbar button and the panel it opens —
        /// "More meeting controls" names an 85x49 button and a 248x263 panel. Matching on
        /// name alone picks whichever comes first, so once the panel is open the match is
        /// the panel, and acting on it hits whatever sits in its middle.
        /// </summary>
        private AutomationElement FindActionable(string token)
        {
            foreach (var root in _roots)
            {
                var hit = SearchActionable(root, token, 0, 16);
                if (hit != null)
                {
                    return hit;
                }
            }

            return null;
        }

        private static AutomationElement SearchActionable(AutomationElement element, string token, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return null;
            }

            var name = Safe(() => element.Name);
            if (!string.IsNullOrEmpty(name) && name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var type = Safe(() => element.ControlType.ToString());
                if (type == "MenuItem" || type == "Button" || type == "TabItem")
                {
                    try
                    {
                        var r = element.BoundingRectangle;
                        if (r.Width > 0 && r.Width < 220 && r.Height > 0 && r.Height < 140)
                        {
                            return element;
                        }
                    }
                    catch { }
                }
            }

            foreach (var child in Children(element))
            {
                var hit = SearchActionable(child, token, depth + 1, maxDepth);
                if (hit != null)
                {
                    return hit;
                }
            }

            return null;
        }

        private static AutomationElement SearchByNamePrefix(AutomationElement element, string prefix, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return null;
            }

            var name = Safe(() => element.Name);
            if (!string.IsNullOrEmpty(name) && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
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

        /// <summary>True when any element's name contains the fragment.</summary>
        public bool AnyNameContains(string fragment)
        {
            foreach (var root in _roots)
            {
                if (SearchContains(root, fragment, 0, 16) != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static AutomationElement SearchContains(AutomationElement element, string fragment, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return null;
            }

            var name = Safe(() => element.Name);
            if (!string.IsNullOrEmpty(name) && name.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return element;
            }

            foreach (var child in Children(element))
            {
                var hit = SearchContains(child, fragment, depth + 1, maxDepth);
                if (hit != null)
                {
                    return hit;
                }
            }

            return null;
        }

        private static bool IsAlive(AutomationElement element)
        {
            try
            {
                _ = element.Properties.ControlType.ValueOrDefault;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static AutomationElement Search(AutomationElement element, string token, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return null;
            }

            var name = Safe(() => element.Name);
            if (!string.IsNullOrEmpty(name) && name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return element;
            }

            foreach (var child in Children(element))
            {
                var hit = Search(child, token, depth + 1, maxDepth);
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
            _cache.Clear();
            _roots.Clear();
            try { _automation.Dispose(); } catch { }
        }
    }
}
