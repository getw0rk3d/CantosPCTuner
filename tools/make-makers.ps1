# Makes assets\makers.bin: who made a network chip, by the first half of its hardware address (Repair > Who's on my network).
# Source: the IEEE Registration Authority's public lists (MA-L and MA-M), https://standards.ieee.org/products-programs/regauth/
#   .\tools\make-makers.ps1                   downloads both lists (about 5 MB)
#   .\tools\make-makers.ps1 -From C:\folder   uses oui.csv and mam.csv from that folder
param([string]$From = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (-not $From) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $From = Join-Path ([IO.Path]::GetTempPath()) 'pctuner-makers'; New-Item -ItemType Directory -Force $From | Out-Null
    foreach ($u in 'oui/oui.csv', 'oui28/mam.csv') { & curl.exe -sS --fail --max-time 120 -o (Join-Path $From (Split-Path $u -Leaf)) "https://standards-oui.ieee.org/$u"; if ($LASTEXITCODE -ne 0) { throw "Couldn't download $u" } }
}
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.IO; using System.IO.Compression; using System.Linq; using System.Text; using System.Text.RegularExpressions;
public static class Makers {
  // "Samsung Electronics Co.,Ltd" -> "Samsung Electronics": without the company's legal form.
  static string Short(string s) {
    s = Regex.Replace(s.Trim(), @"\s+", " ");
    for (int i = 0; i < 5; i++) s = Regex.Replace(s, @"[\s,.]*\b(inc|incorporated|corp|corporation|co|company|ltd|limited|llc|l\.l\.c|gmbh|ag|kg|ab|oy|a/s|as|bv|b\.v|nv|s\.a|sa|sas|s\.p\.a|spa|s\.r\.l|srl|plc|pte|pty|sdn|bhd|k\.k|kk|ltda|international|technologies|technology|holdings)\b\.?\)?$", "", RegexOptions.IgnoreCase).TrimEnd(' ', ',', '.', '(', '-', '&');
    s = Regex.Replace(s, @"^(shenzhen|guangdong|dongguan|hangzhou|beijing|shanghai|zhejiang|guangzhou|sichuan|qingdao|xiamen)\s+(?=\S+\s\S)", "", RegexOptions.IgnoreCase);
    if (s.Length > 4 && s == s.ToUpperInvariant() && Regex.IsMatch(s, "[A-Z]{5}")) s = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());
    return s.Length > 40 ? s.Substring(0, 40).TrimEnd() : s;
  }
  static void Var(BinaryWriter w, uint v) { while (v >= 0x80) { w.Write((byte)(v | 0x80)); v >>= 7; } w.Write((byte)v); }
  public static string Pack(string big, string small, string to) {
    var names = new List<string>(); var at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var lists = new List<List<KeyValuePair<uint, int>>>();
    foreach (var file in new[] { big, small }) {
      var l = new SortedDictionary<uint, int>();
      foreach (Match m in Regex.Matches(File.ReadAllText(file, Encoding.UTF8), "^MA-[LM],([0-9A-F]{6,7}),(?:\"((?:[^\"]|\"\")*)\"|([^,\r\n]*)),", RegexOptions.Multiline)) {
        string n = Short((m.Groups[2].Success ? m.Groups[2].Value.Replace("\"\"", "\"") : m.Groups[3].Value)); if (n.Length < 2 || n == "Private" || n.StartsWith("IEEE Registration")) continue;
        int i; if (!at.TryGetValue(n, out i)) { i = at[n] = names.Count; names.Add(n); }
        l[Convert.ToUInt32(m.Groups[1].Value, 16)] = i;
      }
      lists.Add(l.ToList());
    }
    // The makers with the most blocks come first: their numbers are the shortest.
    var many = lists.SelectMany(l => l).GroupBy(k => k.Value).ToDictionary(g => g.Key, g => g.Count());
    var order = Enumerable.Range(0, names.Count).Where(i => many.ContainsKey(i)).OrderByDescending(i => many[i]).ThenBy(i => names[i], StringComparer.Ordinal).ToList(); var place = new int[names.Count]; for (int i = 0; i < order.Count; i++) place[order[i]] = i;
    using (var f = File.Create(to)) using (var z = new GZipStream(f, CompressionLevel.Optimal)) using (var w = new BinaryWriter(z)) {
      var t = Encoding.UTF8.GetBytes(string.Join("\n", order.Select(i => names[i]))); w.Write(t.Length); w.Write(t);
      foreach (var l in lists) { w.Write(l.Count); uint last = 0; foreach (var k in l) { Var(w, k.Key - last); last = k.Key; } foreach (var k in l) Var(w, (uint)place[k.Value]); }
    }
    return order.Count + " makers, " + lists[0].Count + " + " + lists[1].Count + " blocks, " + new FileInfo(to).Length / 1024 + " KB";
  }
}
'@
[Makers]::Pack((Join-Path $From 'oui.csv'), (Join-Path $From 'mam.csv'), (Join-Path $root 'assets\makers.bin'))
