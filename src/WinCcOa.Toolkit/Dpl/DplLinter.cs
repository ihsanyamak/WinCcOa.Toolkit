using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using WinCcOa.Toolkit.Model;

namespace WinCcOa.Toolkit.Dpl;

public enum DplDiagnosticSeverity
{
    Warning,
    Error
}

public sealed record DplDiagnostic(
    string Code,
    DplDiagnosticSeverity Severity,
    int LineNumber,
    string Message);

public sealed record DplDocumentSummary(
    string? FormatVersion,
    IReadOnlyList<string> DatapointTypes,
    IReadOnlyList<(string DpName, string TypeName, int LineNumber)> Datapoints,
    IReadOnlyList<(string ElementName, int DriverNumber, int LineNumber)> DistributionBindings,
    IReadOnlyList<(string ElementName, string DriverIdent, string Reference, int LineNumber)> PeripheralAddresses,
    int BinaryAlertCount,
    int AnalogAlertCount,
    int ArchiveCount);

public sealed record DplLintReport(
    DplDocumentSummary Summary,
    IReadOnlyList<DplDiagnostic> Diagnostics)
{
    public bool HasErrors => Diagnostics.Any(d => d.Severity == DplDiagnosticSeverity.Error);
    public int ErrorCount => Diagnostics.Count(d => d.Severity == DplDiagnosticSeverity.Error);
    public int WarningCount => Diagnostics.Count(d => d.Severity == DplDiagnosticSeverity.Warning);
}

/// <summary>
/// Parses and statically validates SIMATIC WinCC OA ASCII Manager V4 (<c>.dpl</c>) files,
/// catching space-delimiter bugs (<c>WCCOAascii Error -14</c>), undefined DPT references,
/// duplicate DPs, duplicate S7Plus/OPC UA references, missing <c>_distrib</c> bindings,
/// invalid WinCC OA identifiers, and inverted analog alarm thresholds.
/// </summary>
public static partial class DplLinter
{
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidOaIdentifierRegex();

    [GeneratedRegex(@" {2,}", RegexOptions.CultureInvariant)]
    private static partial Regex MultiSpaceRegex();

    public static DplLintReport ParseAndLint(string dplContent)
    {
        ArgumentNullException.ThrowIfNull(dplContent);

        var diagnostics = new List<DplDiagnostic>();
        var dpts = new HashSet<string>(StringComparer.Ordinal);
        var dptList = new List<string>();
        var dps = new List<(string DpName, string TypeName, int LineNumber)>();
        var seenDps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var distribs = new List<(string ElementName, int DriverNumber, int LineNumber)>();
        var distribElements = new HashSet<string>(StringComparer.Ordinal);
        var addrs = new List<(string ElementName, string DriverIdent, string Reference, int LineNumber)>();
        var seenRefs = new Dictionary<string, (string Element, int Line)>(StringComparer.OrdinalIgnoreCase);

        int binaryAlertCount = 0;
        int analogAlertCount = 0;
        int archiveCount = 0;
        string? formatVersion = null;

        // Track analog alert limits per element to verify ascending bounds
        var analogLimits = new Dictionary<string, List<(int DetailNr, double? Lower, double? Upper, int Line)>>(StringComparer.Ordinal);

        string section = string.Empty;
        string[] lines = dplContent.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            int lineNo = i + 1;
            string raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string trimmed = raw.Trim();
            if (trimmed.StartsWith('#'))
                continue;

            if (trimmed.StartsWith("V ", StringComparison.Ordinal))
            {
                formatVersion = trimmed;
                continue;
            }

            // Section header detection
            if (trimmed == "TypeName")
            {
                section = "TypeName";
                continue;
            }
            if (raw.StartsWith("DpName\tTypeName", StringComparison.Ordinal))
            {
                section = "DpName";
                continue;
            }
            if (raw.StartsWith("ElementName\tAlias", StringComparison.Ordinal))
            {
                section = "Common";
                continue;
            }
            if (raw.StartsWith("Manager/User\tElementName\tTypeName\t_distrib", StringComparison.Ordinal))
            {
                section = "DistributionInfo";
                continue;
            }
            if (raw.StartsWith("Manager/User\tElementName\tTypeName\t_address", StringComparison.Ordinal))
            {
                section = "PeriphAddrMain";
                continue;
            }
            if (raw.StartsWith("Manager/User\tElementName\tTypeName\tDetailNr\t_alert_hdl", StringComparison.Ordinal))
            {
                section = "AlertValue";
                continue;
            }
            if (raw.StartsWith("Manager/User\tElementName\tTypeName\tDetailNr\t_archive", StringComparison.Ordinal))
            {
                section = "ArchiveInfo";
                continue;
            }

            // OA-DPL-001: Space-delimiter bug (WCCOAascii Error -14)
            if (!raw.Contains('\t') && MultiSpaceRegex().IsMatch(raw))
            {
                diagnostics.Add(new DplDiagnostic(
                    "OA-DPL-001",
                    DplDiagnosticSeverity.Error,
                    lineNo,
                    $"Line uses spaces instead of TAB delimiters in section '{section}' (triggers WCCOAascii Error -14)."));
                continue;
            }

            string[] cols = raw.Split('\t');

            switch (section)
            {
                case "TypeName":
                {
                    if (!raw.StartsWith('\t') && cols.Length >= 2)
                    {
                        string head = cols[0].Trim();
                        string dptName = head.Contains('.') ? head[..head.IndexOf('.')] : head;
                        if (!ValidOaIdentifierRegex().IsMatch(dptName))
                        {
                            diagnostics.Add(new DplDiagnostic("OA-DPL-007", DplDiagnosticSeverity.Error, lineNo,
                                $"Invalid WinCC OA DPT identifier '{dptName}'."));
                        }
                        if (dpts.Add(dptName))
                            dptList.Add(dptName);
                    }
                    break;
                }
                case "DpName":
                {
                    if (cols.Length < 2)
                        break;

                    string dpName = cols[0].Trim();
                    string typeName = cols[1].Trim();

                    if (!ValidOaIdentifierRegex().IsMatch(dpName))
                    {
                        diagnostics.Add(new DplDiagnostic("OA-DPL-007", DplDiagnosticSeverity.Error, lineNo,
                            $"Invalid WinCC OA DP identifier '{dpName}' (must match [A-Za-z_][A-Za-z0-9_]*)."));
                    }

                    if (!seenDps.Add(dpName))
                    {
                        diagnostics.Add(new DplDiagnostic("OA-DPL-003", DplDiagnosticSeverity.Error, lineNo,
                            $"Duplicate datapoint name '{dpName}'."));
                    }

                    if (dpts.Count > 0 && !dpts.Contains(typeName))
                    {
                        diagnostics.Add(new DplDiagnostic("OA-DPL-002", DplDiagnosticSeverity.Error, lineNo,
                            $"Datapoint '{dpName}' references undefined DPT '{typeName}'."));
                    }

                    dps.Add((dpName, typeName, lineNo));
                    break;
                }
                case "DistributionInfo":
                {
                    if (cols.Length >= 5)
                    {
                        string el = cols[1].Trim();
                        string drvRaw = cols[4].Trim().TrimStart('\\');
                        int drvNum = int.TryParse(drvRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 1;
                        distribs.Add((el, drvNum, lineNo));
                        distribElements.Add(el);
                    }
                    break;
                }
                case "PeriphAddrMain":
                {
                    if (cols.Length >= 14)
                    {
                        string el = cols[1].Trim();
                        string reference = Unquote(cols[4]);
                        string drvIdent = Unquote(cols[13]);
                        addrs.Add((el, drvIdent, reference, lineNo));

                        if (!string.IsNullOrWhiteSpace(reference))
                        {
                            string key = $"{drvIdent}:{reference}";
                            if (seenRefs.TryGetValue(key, out var existing))
                            {
                                diagnostics.Add(new DplDiagnostic("OA-DPL-004", DplDiagnosticSeverity.Error, lineNo,
                                    $"Duplicate {drvIdent} peripheral address '{reference}' on '{el}' (already bound on '{existing.Element}' at line {existing.Line})."));
                            }
                            else
                            {
                                seenRefs[key] = (el, lineNo);
                            }
                        }
                    }
                    break;
                }
                case "AlertValue":
                {
                    if (cols.Length >= 10)
                    {
                        string el = cols[1].Trim();
                        int detailNr = ParseInt(cols[3]);
                        int alertType = ParseInt(cols[4]);
                        if (detailNr == 0)
                        {
                            if (alertType == WinCcOaConstants.DpConfigAlertBinarySignal) binaryAlertCount++;
                            else if (alertType == WinCcOaConstants.DpConfigAlertNonBinarySignal) analogAlertCount++;
                        }
                        else if (alertType == WinCcOaConstants.AlertDetailRangeMinMax)
                        {
                            double? lower = ParseNullableDouble(cols[5]);
                            double? upper = ParseNullableDouble(cols[6]);
                            if (!analogLimits.TryGetValue(el, out var list))
                            {
                                list = [];
                                analogLimits[el] = list;
                            }
                            list.Add((detailNr, lower, upper, lineNo));
                        }
                    }
                    break;
                }
                case "ArchiveInfo":
                {
                    if (cols.Length >= 5 && ParseInt(cols[3]) == 0)
                        archiveCount++;
                    break;
                }
            }
        }

        // OA-DPL-005: Missing _distrib for _address
        foreach (var addr in addrs)
        {
            if (!distribElements.Contains(addr.ElementName))
            {
                diagnostics.Add(new DplDiagnostic("OA-DPL-005", DplDiagnosticSeverity.Warning, addr.LineNumber,
                    $"Peripheral address on '{addr.ElementName}' has no matching DistributionInfo (_distrib) driver assignment."));
            }
        }

        // OA-DPL-006: Validate monotonic analog alert limits
        foreach (var (el, ranges) in analogLimits)
        {
            double? prevUpper = null;
            foreach (var r in ranges.OrderBy(x => x.DetailNr))
            {
                if (r.Lower.HasValue && r.Upper.HasValue && r.Lower.Value >= r.Upper.Value)
                {
                    diagnostics.Add(new DplDiagnostic("OA-DPL-006", DplDiagnosticSeverity.Error, r.Line,
                        $"Analog alert range DetailNr={r.DetailNr} on '{el}' has inverted limits ({r.Lower} >= {r.Upper})."));
                }

                if (prevUpper.HasValue && r.Lower.HasValue && r.Lower.Value < prevUpper.Value)
                {
                    diagnostics.Add(new DplDiagnostic("OA-DPL-006", DplDiagnosticSeverity.Error, r.Line,
                        $"Analog alert range DetailNr={r.DetailNr} on '{el}' overlaps previous upper limit ({r.Lower} < {prevUpper})."));
                }

                if (r.Upper.HasValue)
                    prevUpper = r.Upper.Value;
            }
        }

        var summary = new DplDocumentSummary(
            FormatVersion: formatVersion,
            DatapointTypes: dptList,
            Datapoints: dps,
            DistributionBindings: distribs,
            PeripheralAddresses: addrs,
            BinaryAlertCount: binaryAlertCount,
            AnalogAlertCount: analogAlertCount,
            ArchiveCount: archiveCount);

        return new DplLintReport(summary, diagnostics);
    }

    /// <summary>
    /// Repairs space-delimited lines (<c>OA-DPL-001</c>, which trigger <c>WCCOAascii Error -14</c>)
    /// by converting runs of two or more spaces outside quoted strings into TAB characters.
    /// </summary>
    public static (string FixedContent, int FixedLineCount) FixSpaceDelimiters(string dplContent)
    {
        ArgumentNullException.ThrowIfNull(dplContent);

        string lineEnding = dplContent.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string[] lines = dplContent.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        string section = string.Empty;
        int fixedCount = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string trimmed = raw.Trim();
            if (trimmed.StartsWith('#') || trimmed.StartsWith("V ", StringComparison.Ordinal))
                continue;

            if (TryDetectSection(raw, trimmed, out string detected))
            {
                section = detected;
                continue;
            }

            if (!string.IsNullOrEmpty(section) && !raw.Contains('\t') && MultiSpaceRegex().IsMatch(raw))
            {
                string repaired = ReplaceMultiSpacesOutsideQuotesWithTabs(raw);
                if (!string.Equals(repaired, raw, StringComparison.Ordinal))
                {
                    lines[i] = repaired;
                    fixedCount++;
                }
            }
        }

        return (string.Join(lineEnding, lines), fixedCount);
    }

    private static bool TryDetectSection(string raw, string trimmed, out string section)
    {
        if (trimmed == "TypeName") { section = "TypeName"; return true; }
        if (raw.StartsWith("DpName\tTypeName", StringComparison.Ordinal)) { section = "DpName"; return true; }
        if (raw.StartsWith("ElementName\tAlias", StringComparison.Ordinal)) { section = "Common"; return true; }
        if (raw.StartsWith("Manager/User\tElementName\tTypeName\t_distrib", StringComparison.Ordinal)) { section = "DistributionInfo"; return true; }
        if (raw.StartsWith("Manager/User\tElementName\tTypeName\t_address", StringComparison.Ordinal)) { section = "PeriphAddrMain"; return true; }
        if (raw.StartsWith("Manager/User\tElementName\tTypeName\tDetailNr\t_alert_hdl", StringComparison.Ordinal)) { section = "AlertValue"; return true; }
        if (raw.StartsWith("Manager/User\tElementName\tTypeName\tDetailNr\t_archive", StringComparison.Ordinal)) { section = "ArchiveInfo"; return true; }
        section = string.Empty;
        return false;
    }

    private static string ReplaceMultiSpacesOutsideQuotesWithTabs(string line)
    {
        var sb = new StringBuilder(line.Length);
        bool inQuotes = false;
        int i = 0;
        while (i < line.Length)
        {
            char c = line[i];
            if (c == '"' && (i == 0 || line[i - 1] != '\\'))
            {
                inQuotes = !inQuotes;
                sb.Append(c);
                i++;
                continue;
            }

            if (!inQuotes && c == ' ')
            {
                int start = i;
                while (i < line.Length && line[i] == ' ')
                    i++;
                int runLen = i - start;
                if (runLen >= 2)
                    sb.Append('\t');
                else
                    sb.Append(' ');
                continue;
            }

            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    private static string Unquote(string value)
    {
        string t = value.Trim();
        if (t.Length >= 2 && t[0] == '"' && t[^1] == '"')
            return t[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
        return t;
    }

    private static int ParseInt(string s) =>
        int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

    private static double? ParseNullableDouble(string s) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
}
