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
        /// Reads the name of the first element whose class matches, used for Zoom's video
        /// pane — the one place that reports mute and camera state without the toolbar.
        /// </summary>
        public string ReadNameByClass(string className)
        {
            foreach (var root in _roots)
            {
                var hit = SearchByClass(root, className, 0, 14);
                if (hit != null)
                {
                    var name = Safe(() => hit.Name);
                    if (!string.IsNullOrEmpty(name))
                    {
                        return name;
                    }
                }
            }

            return null;
        }

        public bool Invoke(string token, string description)
        {
            var element = Find(token);
            if (element == null)
            {
                PluginInstance.Logger.Warning(
                    "'{0}' not available — not in a meeting, or the control is missing from this Zoom view",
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

        private static AutomationElement SearchByClass(AutomationElement element, string className, int depth, int maxDepth)
        {
            if (depth > maxDepth || element == null)
            {
                return null;
            }

            var actual = Safe(() => element.ClassName);
            if (!string.IsNullOrEmpty(actual) && actual.IndexOf(className, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return element;
            }

            foreach (var child in Children(element))
            {
                var hit = SearchByClass(child, className, depth + 1, maxDepth);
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
