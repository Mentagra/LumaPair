using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using System.Xml;

namespace LumaPair
{
    // Only the UI thread loads translations. The monitor worker always uses the same wire format.
    internal static class L
    {
        internal static readonly string[] Codes = {
            "en", "de", "es", "fr", "it", "pl", "pt", "ru", "tr", "uk", "ar", "hi", "ja", "ko", "zh-Hans", "zh-Hant"
        };
        internal static readonly string[] Names = {
            "English", "Deutsch", "Español", "Français", "Italiano", "Polski", "Português (Brasil)",
            "Русский", "Türkçe", "Українська", "العربية", "हिन्दी", "日本語", "한국어", "简体中文", "繁體中文"
        };
        internal static string Current { get; private set; }
        static Dictionary<string,string> labels, diagnostics;
        static readonly string[] Prefixes = {
            "Действует ограничение яркости до", "Ошибка WMI при изменении яркости (", "Ошибка связи с драйвером (0x"
        };

        internal static string Setting(string value)
        {
            return Array.IndexOf(Codes, value) < 0 ? "system" : value;
        }

        internal static string Resolve(string setting, string windows)
        {
            if (Setting(setting) != "system") return setting;
            string[] parts = (windows ?? "").Replace('_','-').ToLowerInvariant().Split('-');
            if (parts[0] == "zh") {
                if (Array.IndexOf(parts,"hans") >= 0) return "zh-Hans";
                foreach (string part in parts)
                    if (part == "hant" || part == "tw" || part == "hk" || part == "mo" || part == "cht")
                        return "zh-Hant";
                return "zh-Hans";
            }
            return Array.IndexOf(Codes,parts[0]) >= 0 ? parts[0] : "en";
        }

        static string[] Read(string tag)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("locale." + tag))
            using (var gzip = new GZipStream(stream,CompressionMode.Decompress))
            using (var reader = new StreamReader(gzip,Encoding.UTF8))
                return reader.ReadToEnd().Split('\n');
        }

        internal static void Select(string setting)
        {
            string tag = Resolve(setting, CultureInfo.CurrentUICulture.Name);
            if (Current == tag) return;
            string[] english = Read("en"), wire = Read("ru");
            string[] selected = tag == "en" ? english : tag == "ru" ? wire : Read(tag);
            labels = new Dictionary<string,string>(StringComparer.Ordinal);
            diagnostics = new Dictionary<string,string>(StringComparer.Ordinal);
            for (int i = 0; i < english.Length; ++i) {
                labels.Add(english[i],selected[i]);
                // S043–S086 are the stable messages exchanged with the monitor worker.
                if (i >= 42 && i < 86) diagnostics.Add(wire[i],selected[i]);
            }
            Current = tag;
        }

        internal static string Text(string english)
        {
            if (labels == null) return english;
            return labels[english];
        }

        internal static string Device(string name)
        {
            if (String.IsNullOrEmpty(name)) return name;
            int suffix = name.LastIndexOf(" №", StringComparison.Ordinal);
            string model = suffix > 0 ? name.Substring(0,suffix) : name;
            if (model != "Встроенный экран" && model != "Монитор" && model != "Экран") return name;
            return Message(model) + name.Substring(model.Length);
        }

        internal static string Message(string value)
        {
            if (String.IsNullOrEmpty(value) || diagnostics == null) return value;
            string translation;
            if (diagnostics.TryGetValue(value, out translation)) return translation;
            int split = value.LastIndexOf(" — ", StringComparison.Ordinal);
            if (split > 0)
                return Device(value.Substring(0,split)) + " — " + Message(value.Substring(split + 3));
            foreach (string prefix in Prefixes)
                if (value.StartsWith(prefix, StringComparison.Ordinal))
                    return diagnostics[prefix] + value.Substring(prefix.Length);
            return value;
        }

        internal static Window ReadWindow(Stream input)
        {
            var xml = new XmlDocument { XmlResolver = null };
            xml.Load(input);
            Theme.Apply(xml);
            // Translate only presentation attributes. Names, bindings and user data stay untouched.
            foreach (XmlAttribute a in xml.SelectNodes("//@Content|//@Text|//@ToolTip|//@AutomationProperties.Name")) {
                string translated;
                if (labels.TryGetValue(a.Value,out translated)) a.Value = translated;
            }
            xml.DocumentElement.SetAttribute("Language",Current);
            if (Current == "ar") xml.DocumentElement.SetAttribute("FlowDirection","RightToLeft");
            using (var reader = new XmlNodeReader(xml))
                return (Window)XamlReader.Load(reader);
        }
    }
}
