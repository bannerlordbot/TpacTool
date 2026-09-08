using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using TpacTool.Lib;

namespace TpacTool.IO
{
    public sealed class ExportListLibrary
    {
        public string Path { get; }
        public string Current { get; set; } = "";
        public Dictionary<string, string> Lists { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public ExportListLibrary(string path)
        {
            Path = path;
            if (File.Exists(path))
            {
                var root = XDocument.Load(path).Root;
                if (root == null || root.Name != "ExportLists" || (string)root.Attribute("version") != "1")
                    throw new InvalidDataException("Unsupported export list library.");
                Current = (string)root.Element("Current") ?? "";
                foreach (var list in root.Elements("List")) Lists.Add((string)list.Attribute("name"), list.Value);
            }
            else
            {
                Save();
            }
        }

        public void Save()
        {
            var document = new XDocument(new XElement("ExportLists", new XAttribute("version", "1"),
                new XElement("Current", Current), Lists.OrderBy(p => p.Key).Select(p =>
                    new XElement("List", new XAttribute("name", p.Key), p.Value))));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path)));
            var temporary = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var writer = XmlWriter.Create(temporary, new XmlWriterSettings { Indent = true, NewLineHandling = NewLineHandling.Entitize }))
                    document.Save(writer);
                if (File.Exists(Path)) File.Replace(temporary, Path, Path + ".bak");
                else File.Move(temporary, Path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        public static string TypeCode(AssetItem asset)
        {
            if (asset.Type == Particle.TYPE_GUID) return "PRT";
            if (asset.Type == ProceduralVectorField.TYPE_GUID) return "PVF";
            var suffix = AssetPackage.GetTypeSuffix(asset.Type);
            return suffix == "_unk" ? asset.Type.ToString() : suffix.Substring(1).ToUpperInvariant();
        }

        public static string Format(IEnumerable<AssetItem> assets) => string.Join(Environment.NewLine,
            assets.Select(a => a.Name + "\t" + TypeCode(a)).Distinct(StringComparer.OrdinalIgnoreCase));

        public static List<AssetItem> Resolve(string text, IEnumerable<AssetItem> assets, IList<string> issues)
        {
            var available = assets.ToList();
            var index = available.ToLookup(a => a.Name + "\t" + TypeCode(a), StringComparer.OrdinalIgnoreCase);
            var byGuid = available.ToLookup(a => a.Name + "\t" + a.Type, StringComparer.OrdinalIgnoreCase);
            var result = new List<AssetItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lineNumber = 0;
            foreach (var raw in ExpandEntries(text))
            {
                lineNumber++;
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var match = Regex.Match(line, @"^(.+?)[\s,]+([^\s,]+)$");
                if (!match.Success) { issues.Add("Entry " + lineNumber + ": expected asset_name TYPE — " + line); continue; }
                var name = match.Groups[1].Value.Trim();
                var type = match.Groups[2].Value.TrimStart('_').ToUpperInvariant();
                if (type.EndsWith(".TPAC")) type = type.Substring(0, type.Length - 5);
                Guid typeGuid;
                if (!new[] { "MET", "MTL", "TEX", "PHY", "SKL", "ANM", "GEO", "MSH", "MRH", "PRT", "SHD", "PVF" }.Contains(type) && !Guid.TryParse(type, out typeGuid))
                { issues.Add("Entry " + lineNumber + ": unknown type " + type); continue; }
                if (Guid.TryParse(type, out typeGuid)) type = typeGuid.ToString();
                var key = name + "\t" + type;
                if (!seen.Add(key)) continue;
                var matches = (Guid.TryParse(type, out typeGuid) ? byGuid[key] : index[key]).ToList();
                if (matches.Count == 0) issues.Add("Not found: " + name + " " + type);
                else foreach (var asset in matches)
                    if (!result.Contains(asset)) result.Add(asset);
            }
            return result;
        }

        private static IEnumerable<string> ExpandEntries(string text)
        {
            foreach (var line in (text ?? "").Split('\n'))
            {
                if (line.TrimStart().StartsWith("#")) continue;
                var parts = line.Split(',');
                for (var i = 0; i < parts.Length; i++)
                {
                    var entry = parts[i].Trim();
                    // Also accept the two-column CSV form: asset_name,MET.
                    if (!entry.Any(char.IsWhiteSpace) && i + 1 < parts.Length && parts[i + 1].Trim().Length > 0 &&
                        !parts[i + 1].Trim().Any(char.IsWhiteSpace))
                        entry += " " + parts[++i].Trim();
                    yield return entry;
                }
            }
        }

    }
}
