using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Offroad.UI
{
    /// <summary>Element factory helpers.</summary>
    public static class K
    {
        public static VisualElement Div(VisualElement parent, params string[] cls)
        {
            var e = new VisualElement();
            foreach (var c in cls) e.AddToClassList(c);
            parent?.Add(e);
            return e;
        }

        public static Label Text(VisualElement parent, string text, params string[] cls)
        {
            var l = new Label(text);
            foreach (var c in cls) l.AddToClassList(c);
            parent?.Add(l);
            return l;
        }

        public static VisualElement Icon(VisualElement parent, string icon, params string[] cls)
        {
            var e = Div(parent, cls);
            SetIcon(e, icon);
            return e;
        }

        public static void SetIcon(VisualElement e, string icon)
        {
            var t = Resources.Load<Texture2D>("UI/Icons/" + icon);
            e.style.backgroundImage = t ? new StyleBackground(t) : new StyleBackground(StyleKeyword.None);
        }

        public static void Show(VisualElement e, bool on)
        {
            if (on) e.RemoveFromClassList("hidden");
            else e.AddToClassList("hidden");
        }

        public static void KeyHint(VisualElement parent, string key, string label)
        {
            var h = Div(parent, "key-hint");
            Text(h, key, "key");
            Text(h, label, "key-label");
        }

        public static Label Button(VisualElement parent, string text, Action click, params string[] cls)
        {
            var b = Text(parent, text, "btn");
            foreach (var c in cls) b.AddToClassList(c);
            b.RegisterCallback<ClickEvent>(_ => { UIRoot.Click(); click?.Invoke(); });
            return b;
        }

        public static VisualElement Header(VisualElement parent, string title, string sub = null)
        {
            var h = Div(parent, "screen-header");
            var wrap = Div(h, "screen-title-wrap");
            Text(wrap, title, "screen-title");
            if (!string.IsNullOrEmpty(sub)) Text(h, sub, "screen-sub");
            return h;
        }

        public static (VisualElement root, VisualElement fill, Label value) Stat(VisualElement parent, string label)
        {
            var s = Div(parent, "stat");
            var head = Div(s, "stat__head");
            Text(head, label, "stat__label");
            var v = Text(head, "", "stat__value");
            var bar = Div(s, "stat__bar");
            var fill = Div(bar, "stat__fill");
            return (s, fill, v);
        }

        public static string Money(int m) => "$" + m.ToString("N0").Replace(",", " ");
    }

    /// <summary>One selectable row of a menu (button or ‹ option ›).</summary>
    public class MenuItem
    {
        public VisualElement el;
        public Label label, value;
        public Func<bool> enabled = () => true;
        public Action activate;
        public Action<int> change;   // option rows: -1 / +1
        public Func<string> valueText;

        public bool Enabled => enabled == null || enabled();

        public void Refresh()
        {
            if (value != null && valueText != null) value.text = valueText();
            el.EnableInClassList("menu-item--disabled", !Enabled);
        }
    }

    /// <summary>Vertical list navigated by keyboard / gamepad / mouse.</summary>
    public class MenuList
    {
        public readonly List<MenuItem> items = new List<MenuItem>();
        public readonly VisualElement container;
        public int index;
        public bool wrap = true;
        public Action<int> focused;

        public MenuList(VisualElement container) { this.container = container; }

        public MenuItem Add(string text, Action activate, Func<bool> enabled = null)
        {
            var el = K.Div(container, "menu-item");
            var lbl = K.Text(el, text, "menu-item__label");
            var it = new MenuItem { el = el, label = lbl, activate = activate, enabled = enabled };
            Hook(it);
            items.Add(it);
            it.Refresh();
            return it;
        }

        public MenuItem AddOption(string text, Func<string> value, Action<int> change)
        {
            var el = K.Div(container, "menu-item");
            var lbl = K.Text(el, text, "menu-item__label");
            var valWrap = K.Div(el, "menu-item__value");
            var left = K.Icon(valWrap, "arrow_left", "row__icon");
            var val = K.Text(valWrap, "", "menu-item__value");
            var right = K.Icon(valWrap, "arrow_right", "row__icon");
            left.style.width = 22; left.style.height = 22; left.style.marginRight = 8;
            right.style.width = 22; right.style.height = 22; right.style.marginLeft = 8;
            var it = new MenuItem { el = el, label = lbl, value = val, valueText = value, change = change, activate = () => change(1) };
            left.RegisterCallback<ClickEvent>(e => { UIRoot.Click(); change(-1); it.Refresh(); e.StopPropagation(); });
            right.RegisterCallback<ClickEvent>(e => { UIRoot.Click(); change(1); it.Refresh(); e.StopPropagation(); });
            Hook(it);
            items.Add(it);
            it.Refresh();
            return it;
        }

        public void AddCustom(MenuItem it)
        {
            Hook(it);
            items.Add(it);
        }

        void Hook(MenuItem it)
        {
            it.el.RegisterCallback<PointerEnterEvent>(_ => Focus(items.IndexOf(it)));
            it.el.RegisterCallback<ClickEvent>(_ =>
            {
                Focus(items.IndexOf(it));
                if (it.Enabled) { UIRoot.Click(); it.activate?.Invoke(); RefreshAll(); }
            });
        }

        public void Clear()
        {
            foreach (var i in items) i.el.RemoveFromHierarchy();
            items.Clear();
            index = 0;
        }

        public void Focus(int i)
        {
            if (items.Count == 0) return;
            i = Mathf.Clamp(i, 0, items.Count - 1);
            if (i != index) UIRoot.Hover();
            index = i;
            for (int k = 0; k < items.Count; k++)
            {
                items[k].el.EnableInClassList("menu-item--focused", k == index);
                items[k].el.EnableInClassList("row--selected", k == index);
            }
            focused?.Invoke(index);
            var sv = items[index].el.GetFirstAncestorOfType<ScrollView>();
            sv?.ScrollTo(items[index].el);
        }

        public void RefreshAll()
        {
            foreach (var i in items) i.Refresh();
        }

        public MenuItem Current => index >= 0 && index < items.Count ? items[index] : null;

        /// <summary>Poll navigation input. Returns true when something was activated.</summary>
        public bool Tick()
        {
            if (items.Count == 0) return false;
            if (GameInput.Down(GameInput.NavDown)) Step(1);
            if (GameInput.Down(GameInput.NavUp)) Step(-1);
            var cur = Current;
            if (cur?.change != null)
            {
                if (GameInput.Down(GameInput.NavLeft)) { cur.change(-1); UIRoot.Click(); cur.Refresh(); }
                if (GameInput.Down(GameInput.NavRight)) { cur.change(1); UIRoot.Click(); cur.Refresh(); }
            }
            if (GameInput.Down(GameInput.Confirm) && cur != null && cur.Enabled)
            {
                UIRoot.Click();
                cur.activate?.Invoke();
                RefreshAll();
                return true;
            }
            return false;
        }

        void Step(int d)
        {
            int n = items.Count;
            int i = index;
            for (int k = 0; k < n; k++)
            {
                i += d;
                if (wrap) i = (i + n) % n;
                else i = Mathf.Clamp(i, 0, n - 1);
                break;
            }
            Focus(i);
        }
    }

    public abstract class UIScreen
    {
        public VisualElement root;
        public UIRoot ui;
        public bool Visible => root != null && !root.ClassListContains("hidden");

        public virtual void Build(UIRoot u, VisualElement parent)
        {
            ui = u;
            root = K.Div(parent, "layer", "hidden");
        }

        public virtual void Show() => K.Show(root, true);
        public virtual void Hide() => K.Show(root, false);
        public virtual void Tick() { }
    }
}
