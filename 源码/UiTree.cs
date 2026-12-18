using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;

internal sealed class UiElement
{
    internal string Id, Text, Description, ResourceId, Package;
    internal Rectangle Bounds;
    internal bool Clickable;
    internal Point Center { get { return new Point(Bounds.Left + Bounds.Width / 2, Bounds.Top + Bounds.Height / 2); } }
}
internal sealed class UiTree
{
    internal bool ContainsPassword;
    internal readonly List<UiElement> Elements = new List<UiElement>();
    private static string Short(string text) { return text.Length > 100 ? text.Substring(0, 100) : text; }
    internal static UiTree Parse(string raw)
    {
        var result = new UiTree();
        var xml = Regex.Match(raw, @"<\?xml[\s\S]*</hierarchy>");
        if (!xml.Success) return result;
        var document = new XmlDocument { XmlResolver = null };
        using (var reader = XmlReader.Create(new StringReader(xml.Value), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4000000 })) document.Load(reader);
        result.ContainsPassword = document.SelectSingleNode("//node[@password='true']") != null;
        foreach (XmlElement node in document.SelectNodes("//node[not(ancestor-or-self::node[@password='true'])]"))
        {
            if (node.GetAttribute("password") == "true" || node.GetAttribute("enabled") == "false") continue;
            var bounds = Regex.Match(node.GetAttribute("bounds"), @"^\[(\d+),(\d+)\]\[(\d+),(\d+)\]$");
            if (!bounds.Success) continue;
            int x1 = Int32.Parse(bounds.Groups[1].Value), y1 = Int32.Parse(bounds.Groups[2].Value), x2 = Int32.Parse(bounds.Groups[3].Value), y2 = Int32.Parse(bounds.Groups[4].Value);
            if (x2 <= x1 || y2 <= y1 || x2 > 10000 || y2 > 10000) continue;
            bool clickable = node.GetAttribute("clickable") == "true";
            string text = node.GetAttribute("text"), description = node.GetAttribute("content-desc"), resource = node.GetAttribute("resource-id");
            if (text.Length == 0 && description.Length == 0 && !clickable) continue;
            if (clickable && text.Length == 0 && description.Length == 0)
                text = String.Join(" ", node.SelectNodes(".//node[not(ancestor-or-self::node[@password='true'])]").Cast<XmlElement>().Select(e => e.GetAttribute("text")).Where(t => t.Length != 0).Take(2));
            result.Elements.Add(new UiElement { Id = "n" + result.Elements.Count, Text = Short(text), Description = Short(description), ResourceId = resource,
                Package = node.GetAttribute("package"), Clickable = clickable, Bounds = Rectangle.FromLTRB(x1, y1, x2, y2) });
            if (result.Elements.Count >= 140) break;
        }
        return result;
    }
    internal static string Summary(IEnumerable<UiElement> elements)
    {
        return String.Join("\n", elements.Select(e => e.Id + (e.Clickable ? " [可点击] " : " [文字] ") + J.Encode(e.Text.Length != 0 ? e.Text : e.Description) +
            (e.Description.Length != 0 && e.Text.Length != 0 ? " 描述=" + J.Encode(e.Description) : "") + " id=" + e.ResourceId));
    }
    internal static bool SameControls(IEnumerable<UiElement> first, IEnumerable<UiElement> second)
    {
        Func<UiElement, string> signature = e => J.Encode(new object[] { e.Package, e.ResourceId, e.Text, e.Description, e.Clickable, e.Bounds.X, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height });
        return first.Select(signature).OrderBy(s => s, StringComparer.Ordinal).SequenceEqual(second.Select(signature).OrderBy(s => s, StringComparer.Ordinal));
    }
}
