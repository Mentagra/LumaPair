using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Xml;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace LumaPair
{
    // One palette for the UI thread. The agent and hardware worker never read theme settings.
    internal static class Theme
    {
        internal enum Palette { Light, Dark, Contrast }
        internal static Palette Current { get; private set; }
        internal static bool Dark { get { return Current == Palette.Dark; } }
        internal static bool HighContrast { get { return Current == Palette.Contrast; } }
        static readonly Dictionary<string,SolidColorBrush> brushes = new Dictionary<string,SolidColorBrush>();

        internal static Palette Resolve(int choice, bool windowsDark, bool contrast)
        {
            if (contrast) return Palette.Contrast;
            if (choice == 1) return Palette.Light;
            return choice == 2 || windowsDark ? Palette.Dark : Palette.Light;
        }

        internal static Palette Read(int choice)
        {
            bool dark = false;
            if (choice == 0) {
                try {
                    object value = Registry.GetValue(
                        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                        "AppsUseLightTheme", 1);
                    dark = Object.Equals(value, 0);
                } catch (UnauthorizedAccessException) { }
                  catch (System.Security.SecurityException) { }
                  catch (System.IO.IOException) { }
            }
            return Resolve(choice, dark, SystemParameters.HighContrast);
        }

        static Color paper, ink, selected, onSelected, link;
        internal static bool Select(Palette palette)
        {
            // Contrast schemes can change without leaving high contrast mode.
            if (Current == palette && (!HighContrast ||
                (paper == SystemColors.WindowColor && ink == SystemColors.WindowTextColor &&
                 selected == SystemColors.HighlightColor && onSelected == SystemColors.HighlightTextColor &&
                 link == SystemColors.HotTrackColor))) return false;
            Current = palette;
            if (HighContrast) {
                paper = SystemColors.WindowColor;
                ink = SystemColors.WindowTextColor;
                selected = SystemColors.HighlightColor;
                onSelected = SystemColors.HighlightTextColor;
                link = SystemColors.HotTrackColor;
            }
            brushes.Clear();
            return true;
        }

        // The light design tokens are shared by the compressed XAML and dynamically built rows.
        // Resolve them before XAML templates freeze their brushes. Decorative colors stay local.
        static string Tint(string value)
        {
            if (Current == Palette.Light) return value;
            switch (value) {
                case "#F5F6FB": case "#F6F6FB": return Dark ? "#151621" : paper.ToString();
                case "#FFFFFF": return Dark ? "#202230" : paper.ToString();
                case "#FAFAFD": case "#FBFBFE": return Dark ? "#2A2D40" : paper.ToString();
                case "#E2E5F0": case "#E3E5F0": case "#E4E6EF": case "#EBECF4":
                    return Dark ? "#393C50" : ink.ToString();
                case "#DBDCEE": case "#D9DBE9": case "#CCCFE4": return Dark ? "#53576F" : ink.ToString();
                case "#20243C": case "#22253F": case "#232840": return Dark ? "#F4F3FB" : ink.ToString();
                case "#606880": case "#555D77": case "#626983": case "#636881": case "#566588": case "#80859B":
                    return Dark ? "#B8BED6" : ink.ToString();
                case "#5A48C9": case "#5141BB": case "#7468B5": case "#5344B4": case "#7764D8":
                case "#5643C3": case "#6554CB": case "#7F69CE": case "#887CE2": case "#9187E5":
                    return Dark ? "#C3B7FF" : ink.ToString();
                case "#5844BF": return Dark ? "#C3B7FF" : link.ToString();
                case "#D45211": case "#AA4708": case "#A45219": case "#EEB273": case "#9A3D0D":
                case "#A9410B": case "#9C380A": return Dark ? "#FFB478" : ink.ToString();
                case "#A43D08": return Dark ? "#FFB478" : onSelected.ToString();
                case "#F0F3FA": case "#F2F3FB": case "#F6F5FF": return Dark ? "#303448" : paper.ToString();
                case "#E7E3FF": case "#DEDAF8": return Dark ? "#49416F" : paper.ToString();
                case "#EBE8FF": case "#EEECFF": case "#F0EDFF": case "#EEEBFF": case "#EFECFF":
                    return Dark ? "#38315B" : paper.ToString();
                case "#E8F2FF": return Dark ? "#243C58" : paper.ToString();
                case "#265895": return Dark ? "#ABDAFF" : ink.ToString();
                case "#F7EAF8": return Dark ? "#452D4F" : paper.ToString();
                case "#854392": return Dark ? "#EBB9F6" : ink.ToString();
                case "#FFF0DC": return Dark ? "#4B3025" : paper.ToString();
                case "#FFFBFF": return Dark ? "#FFFFFF" : paper.ToString();
                case "#FFEED8": return Dark ? "#4B3025" : selected.ToString();
                case "#A7ADBF": return Dark ? "#676C80" : ink.ToString();
                case "#6150D4": return Dark ? "#8069EE" : ink.ToString();
                case "#DD5A13": return Dark ? "#DA570B" : ink.ToString();
                case "#27214E": return Dark ? "#FFFFFF" : selected.ToString();
                case "#2AA583": case "#9DA5B7": case "#D98C37": return Dark ? value : ink.ToString();
                // Header artwork and brightness controls.
                case "#392E8F": return Dark ? "#282061" : paper.ToString();
                case "#6350C2": return Dark ? "#463789" : paper.ToString();
                case "#C17DB2": return Dark ? "#834D85" : paper.ToString();
                case "#FFAC63": return Dark ? "#CA6F48" : paper.ToString();
                case "#F5F1FF": case "#FFB249": case "#FFBE65": case "#72FFFFFF":
                case "#4CFFFFFF": case "White": return Dark ? value : ink.ToString();
                case "#FF972E": case "#24FFFFFF": case "#56FFFFFF": case "#A0F97316":
                    return Dark ? value : paper.ToString();
                default: return value;
            }
        }

        internal static SolidColorBrush Brush(string token)
        {
            SolidColorBrush result;
            if (!brushes.TryGetValue(token, out result)) {
                result = (SolidColorBrush)new BrushConverter().ConvertFromString(Tint(token));
                result.Freeze();
                brushes.Add(token,result);
            }
            return result;
        }

        internal static void Apply(XmlDocument xml)
        {
            if (Current == Palette.Light) return;
            foreach (XmlAttribute a in xml.SelectNodes("//@Background|//@Foreground|//@BorderBrush|//@Color|//@Fill|//@Stroke|//@Value")) {
                if (a.Value == "White" || a.Value.StartsWith("#",StringComparison.Ordinal)) a.Value = Tint(a.Value);
            }
            if (HighContrast)
                foreach (XmlElement art in xml.GetElementsByTagName("Viewbox")) art.SetAttribute("Visibility","Collapsed");
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        internal static void StyleWindow(Window window)
        {
            window.Background = Brush("#FFFFFF");
            window.Foreground = Brush("#20243C");
            if (!Dark) return;
            var source = window.Owner ?? window;
            var bar = source.TryFindResource("NightScroll") as Style;
            if (bar != null) window.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = bar;
            window.SourceInitialized += delegate {
                int enable = 1;
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (DwmSetWindowAttribute(hwnd,20,ref enable,sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd,19,ref enable,sizeof(int));
            };
        }

        // Keep the OS menu renderer for native high contrast colors.
        sealed class DarkMenu : Forms.ToolStripProfessionalRenderer
        {
            internal DarkMenu() : base(new DarkTable()) { RoundedEdges = false; }
            protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = MenuColor("#20243C");
                base.OnRenderArrow(e);
            }
        }
        static Drawing.Color MenuColor(string token)
        {
            Color c = Brush(token).Color;
            return Drawing.Color.FromArgb(c.R,c.G,c.B);
        }
        sealed class DarkTable : Forms.ProfessionalColorTable
        {
            public override Drawing.Color ToolStripDropDownBackground { get { return MenuColor("#FFFFFF"); } }
            public override Drawing.Color MenuBorder { get { return MenuColor("#DBDCEE"); } }
            public override Drawing.Color MenuItemBorder { get { return MenuColor("#7F69CE"); } }
            public override Drawing.Color MenuItemSelected { get { return MenuColor("#EEECFF"); } }
            public override Drawing.Color SeparatorDark { get { return MenuColor("#DBDCEE"); } }
            public override Drawing.Color SeparatorLight { get { return ToolStripDropDownBackground; } }
            public override Drawing.Color ImageMarginGradientBegin { get { return ToolStripDropDownBackground; } }
            public override Drawing.Color ImageMarginGradientMiddle { get { return ToolStripDropDownBackground; } }
            public override Drawing.Color ImageMarginGradientEnd { get { return ToolStripDropDownBackground; } }
        }
        internal static void StyleMenu(Forms.ToolStrip strip)
        {
            if (!Dark) return;
            strip.Renderer = new DarkMenu();
            strip.ForeColor = MenuColor("#20243C");
            foreach (Forms.ToolStripItem child in strip.Items) {
                var item = child as Forms.ToolStripMenuItem;
                if (item != null && item.HasDropDownItems) StyleMenu(item.DropDown);
            }
        }
    }
}
