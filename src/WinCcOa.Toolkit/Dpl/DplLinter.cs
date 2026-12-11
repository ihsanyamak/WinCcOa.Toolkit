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
/// inverted analog alarm limits, invalid WinCC OA identifiers, missing <c>_address.._datatype</c>
/// transformation codes (<c>OA-DPL-008</c>), and misconfigured <c>_alert_class..*</c> class names (<c>OA-DPL-009</c>).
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

        var analogLimits = new Dictionary<string, List<(int DetailNr, double? Lower, double? Upper, int Line)>>(StringComparer.Ordinal);

        string section = string.Empty;
        var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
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

            if (TryDetectSection(raw, trimmed, out string detectedSection, out var detectedMap))
            {
                section = detectedSection;
                colMap = detectedMap;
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
                    string dpName = GetCol(cols, colMap, "DpName", 0);
                    string typeName = GetCol(cols, colMap, "TypeName", 1);
                    if (string.IsNullOrEmpty(dpName) || string.IsNullOrEmpty(typeName))
                        break;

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
                    string el = GetCol(cols, colMap, "ElementName", 1);
                    string drvRaw = GetCol(cols, colMap, "_distrib.._driver", 4).TrimStart('\\');
                    if (string.IsNullOrEmpty(el))
                        break;

                    int drvNum = int.TryParse(drvRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 1;
                    distribs.Add((el, drvNum, lineNo));
                    distribElements.Add(el);
                    break;
                }
                case "PeriphAddrMain":
                {
                    string el = GetCol(cols, colMap, "ElementName", 1);
                    if (string.IsNullOrEmpty(el))
                        break;

                    string reference = Unquote(GetCol(cols, colMap, "_address.._reference", 4));
                    string drvIdent = Unquote(GetCol(cols, colMap, "_address.._drv_ident", 13));
                    addrs.Add((el, drvIdent, reference, lineNo));

                    // OA-DPL-008: Verify _address.._datatype is present and non-zero for S7PLUS / OPCUA drivers
                    if (drvIdent.Equals("S7PLUS", StringComparison.OrdinalIgnoreCase)
                        || drvIdent.Equals("OPCUA", StringComparison.OrdinalIgnoreCase))
                    {
                        bool hasDatatypeCol = colMap.TryGetValue("_address.._datatype", out int dtIdx) && dtIdx < cols.Length;
                        int dtVal = hasDatatypeCol ? ParseInt(cols[dtIdx]) : 0;
                        if (!hasDatatypeCol || dtVal <= 0)
                        {
                            diagnostics.Add(new DplDiagnostic("OA-DPL-008", DplDiagnosticSeverity.Warning, lineNo,
                                $"{drvIdent} peripheral address on '{el}' is missing a valid '_address.._datatype' transformation code (e.g. 1001/1002 for S7PLUS, 750 for OPCUA)."));
                        }
                    }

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
                    break;
                }
                case "AlertValue":
                {
                    string el = GetCol(cols, colMap, "ElementName", 1);
                    if (string.IsNullOrEmpty(el))
                        break;

                    int detailNr = ParseInt(GetCol(cols, colMap, "DetailNr", 3));
                    int alertType = ParseInt(GetCol(cols, colMap, "_alert_hdl.._type", 4));
                    string alertClass = Unquote(GetCol(cols, colMap, "_alert_hdl.._class", 10));

                    // OA-DPL-009: Catch invalid config-name alert class (_alert_class.._alert instead of _AlertClass DP like alert./warning.)
                    if (alertClass.StartsWith("_alert_class..", StringComparison.OrdinalIgnoreCase))
                    {
                        diagnostics.Add(new DplDiagnostic("OA-DPL-009", DplDiagnosticSeverity.Error, lineNo,
                            $"Alert class '{alertClass}' on '{el}' uses a config name instead of an _AlertClass datapoint name (expected e.g. 'warning.', 'alert.', or 'danger.')."));
                    }

                    if (detailNr == 0)
                    {
                        if (alertType == WinCcOaConstants.DpConfigAlertBinarySignal) binaryAlertCount++;
                        else if (alertType == WinCcOaConstants.DpConfigAlertNonBinarySignal) analogAlertCount++;
                    }
                    else if (alertType == WinCcOaConstants.AlertDetailRangeMinMax)
                    {
                        double? lower = ParseNullableDouble(GetCol(cols, colMap, "_alert_hdl.._l_limit", 5));
                        double? upper = ParseNullableDouble(GetCol(cols, colMap, "_alert_hdl.._u_limit", 6));
                        if (!analogLimits.TryGetValue(el, out var list))
                        {
                            list = [];
                            analogLimits[el] = list;
                        }
                        list.Add((detailNr, lower, upper, lineNo));
                    }
                    break;
                }
                case "ArchiveInfo":
                {
                    string el = GetCol(cols, colMap, "ElementName", 1);
                    if (!string.IsNullOrEmpty(el) && ParseInt(GetCol(cols, colMap, "DetailNr", 3)) == 0)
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

            if (TryDetectSection(raw, trimmed, out string detected, out _))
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

    private static bool TryDetectSection(string raw, string trimmed, out string section, out Dictionary<string, int> colMap)
    {
        colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        if (trimmed == "TypeName")
        {
            section = "TypeName";
            return true;
        }

        if (!raw.Contains('\t'))
        {
            section = string.Empty;
            return false;
        }

        string[] headers = raw.Split('\t');
        for (int i = 0; i < headers.Length; i++)
        {
            string key = headers[i].Trim();
            if (!string.IsNullOrEmpty(key) && !colMap.ContainsKey(key))
                colMap[key] = i;
        }

        if (colMap.ContainsKey("DpName") && colMap.ContainsKey("TypeName"))
        {
            section = "DpName";
            return true;
        }
        if (colMap.ContainsKey("ElementName") && (colMap.ContainsKey("Alias") || colMap.ContainsKey("Comment") || colMap.ContainsKey("Unit") || colMap.ContainsKey("Format")))
        {
            section = "Common";
            return true;
        }
        if (colMap.Keys.Any(k => k.StartsWith("_distrib..", StringComparison.OrdinalIgnoreCase)))
        {
            section = "DistributionInfo";
            return true;
        }
        if (colMap.Keys.Any(k => k.StartsWith("_address..", StringComparison.OrdinalIgnoreCase)))
        {
            section = "PeriphAddrMain";
            return true;
        }
        if (colMap.Keys.Any(k => k.StartsWith("_alert_hdl..", StringComparison.OrdinalIgnoreCase)))
        {
            section = "AlertValue";
            return true;
        }
        if (colMap.Keys.Any(k => k.StartsWith("_archive..", StringComparison.OrdinalIgnoreCase)))
        {
            section = "ArchiveInfo";
            return true;
        }

        colMap.Clear();
        section = string.Empty;
        return false;
    }

    private static string GetCol(string[] cols, Dictionary<string, int> colMap, string headerName, int fallbackIndex)
    {
        int idx = colMap.TryGetValue(headerName, out int mapped) ? mapped : fallbackIndex;
        return idx >= 0 && idx < cols.Length ? cols[idx].Trim() : string.Empty;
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
