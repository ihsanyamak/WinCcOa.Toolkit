using System.Globalization;
using System.Text;
using WinCcOa.Toolkit.Dpl;
using WinCcOa.Toolkit.Model;

namespace WinCcOa.Toolkit.Ctrl;

/// <summary>
/// Generates a self-contained WinCC OA CTRL provisioning script (<c>provision.ctl</c>) using
/// official symbolic constants (<c>dpTypeCreate</c>, <c>dpCreate</c>, <c>dpSetWait</c>) to
/// configure DPTs, DPs, S7Plus/OPC UA peripheral addresses, <c>_alert_hdl</c>, <c>_archive</c>,
/// and <c>_common</c> directly via the WinCC OA CTRL Manager.
/// </summary>
public static class CtrlProvisioningGenerator
{
    public static string Generate(WinCcOaProjectModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var sb = new StringBuilder();
        sb.AppendLine($"// WinCcOa.Toolkit — CTRL Mass Provisioning Script: {model.ProjectName}");
        sb.AppendLine($"// Target PLC: {model.PlcName} | Driver: {model.Driver} (Driver #{model.DriverNumber}, Connection: {model.ConnectionName})");
        sb.AppendLine("// Run via WinCC OA CTRL Manager: WCCOActrl provision.ctl");
        sb.AppendLine();
        sb.AppendLine("main()");
        sb.AppendLine("{");
        sb.AppendLine($"  DebugTN(\"[WinCcOa.Toolkit] Starting provisioning for {Escape(model.ProjectName)}...\");");
        sb.AppendLine("  createDatapointTypes();");
        sb.AppendLine("  createDatapoints();");
        sb.AppendLine("  configureCommonMetadata();");
        sb.AppendLine("  configurePeripheralAddresses();");
        sb.AppendLine("  configureAlerts();");
        sb.AppendLine("  configureArchives();");
        sb.AppendLine($"  DebugTN(\"[WinCcOa.Toolkit] Provisioning finished ({model.DatapointTypes.Count} DPTs, {model.Datapoints.Count} DPs, {model.Addresses.Count} addresses).\");");
        sb.AppendLine("}");
        sb.AppendLine();

        WriteCreateDpts(sb, model.DatapointTypes);
        WriteCreateDps(sb, model.Datapoints);
        WriteConfigureCommon(sb, model.CommonConfigs);
        WriteConfigureAddresses(sb, model.Addresses);
        WriteConfigureAlerts(sb, model.BinaryAlerts, model.AnalogAlerts);
        WriteConfigureArchives(sb, model.Archives);

        return sb.ToString();
    }

    private static void WriteCreateDpts(StringBuilder sb, IReadOnlyList<DatapointTypeDefinition> dpts)
    {
        sb.AppendLine("void createDatapointTypes()");
        sb.AppendLine("{");
        foreach (var dpt in dpts)
        {
            sb.AppendLine($"  if (!dpTypeExists(\"{Escape(dpt.TypeName)}\"))");
            sb.AppendLine("  {");
            sb.AppendLine("    dyn_dyn_string xxdepes;");
            sb.AppendLine("    dyn_dyn_int xxdepei;");
            sb.AppendLine($"    xxdepes[1] = makeDynString(\"{Escape(dpt.TypeName)}\");");
            sb.AppendLine("    xxdepei[1] = makeDynInt(DPEL_STRUCT);");

            int row = 2;
            foreach (var child in dpt.Children)
                AppendDptCtrlNode(sb, child, depth: 1, ref row);

            sb.AppendLine("    dpTypeCreate(xxdepes, xxdepei);");
            sb.AppendLine("  }");
        }
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void AppendDptCtrlNode(StringBuilder sb, DptNode node, int depth, ref int row)
    {
        var empties = string.Concat(Enumerable.Repeat("\"\", ", depth));
        string nameStr = $"{empties}\"{Escape(node.Name)}\"";
        string typeConst = WinCcOaConstants.ToCtrlDpelConstant(node.ElementType);
        string typeEmpties = string.Concat(Enumerable.Repeat("0, ", depth));

        sb.AppendLine($"    xxdepes[{row}] = makeDynString({nameStr});");
        sb.AppendLine($"    xxdepei[{row}] = makeDynInt({typeEmpties}{typeConst});");
        row++;

        if (node.Children is { Count: > 0 })
        {
            foreach (var child in node.Children)
                AppendDptCtrlNode(sb, child, depth + 1, ref row);
        }
    }

    private static void WriteCreateDps(StringBuilder sb, IReadOnlyList<DatapointInstance> dps)
    {
        sb.AppendLine("void createDatapoints()");
        sb.AppendLine("{");
        foreach (var dp in dps)
        {
            sb.AppendLine($"  if (!dpExists(\"{Escape(dp.DpName)}\")) dpCreate(\"{Escape(dp.DpName)}\", \"{Escape(dp.TypeName)}\");");
        }
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void WriteConfigureCommon(StringBuilder sb, IReadOnlyList<CommonMetadataConfig> items)
    {
        sb.AppendLine("void configureCommonMetadata()");
        sb.AppendLine("{");
        foreach (var item in items)
        {
            sb.AppendLine($"  dpSetDescription(\"{Escape(item.DpePath)}\", \"{Escape(item.DescriptionEn)}\");");
            if (!string.IsNullOrWhiteSpace(item.Unit))
                sb.AppendLine($"  dpSetUnit(\"{Escape(item.DpePath)}\", \"{Escape(item.Unit)}\");");
            if (!string.IsNullOrWhiteSpace(item.Format))
                sb.AppendLine($"  dpSetFormat(\"{Escape(item.DpePath)}\", \"{Escape(item.Format)}\");");
        }
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void WriteConfigureAddresses(StringBuilder sb, IReadOnlyList<PeripheralAddressConfig> addrs)
    {
        sb.AppendLine("void configurePeripheralAddresses()");
        sb.AppendLine("{");
        foreach (var addr in addrs)
        {
            string drvIdent = addr.Driver == PlcDriverKind.S7Plus ? "S7PLUS" : "OPCUA";
            string dirConst = WinCcOaConstants.ToCtrlDirectionConstant(addr.Direction);
            sb.AppendLine($"  dpSetWait(");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_distrib.._type\", DPCONFIG_DISTRIBUTION_INFO,");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_distrib.._driver\", {addr.DriverNumber});");
            int datatype = addr.Datatype > 0
                ? addr.Datatype
                : (addr.Driver == PlcDriverKind.OpcUa ? WinCcOaConstants.DatatypeOpcUaDefault : WinCcOaConstants.DatatypeS7PlusDefault);
            sb.AppendLine($"  dpSetWait(");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._type\", DPCONFIG_PERIPH_ADDR_MAIN,");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._drv_ident\", \"{drvIdent}\",");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._datatype\", {datatype.ToString(CultureInfo.InvariantCulture)},");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._connection\", \"{Escape(addr.ConnectionName)}\",");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._reference\", \"{Escape(addr.Reference)}\",");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._poll_group\", \"{Escape(addr.PollOrSubscriptionGroup)}\",");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._direction\", {dirConst},");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._lowlevel\", {(addr.LowLevelComparison ? "TRUE" : "FALSE")},");
            sb.AppendLine($"    \"{Escape(addr.DpePath)}:_address.._active\", {(addr.Active ? "TRUE" : "FALSE")});");
        }
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void WriteConfigureAlerts(
        StringBuilder sb,
        IReadOnlyList<BinaryAlertConfig> binaryAlerts,
        IReadOnlyList<AnalogAlertConfig> analogAlerts)
    {
        sb.AppendLine("void configureAlerts()");
        sb.AppendLine("{");
        foreach (var bin in binaryAlerts)
        {
            sb.AppendLine($"  dpSetWait(\"{Escape(bin.DpePath)}:_alert_hdl.._active\", FALSE);");
            sb.AppendLine($"  dpSetWait(");
            sb.AppendLine($"    \"{Escape(bin.DpePath)}:_alert_hdl.._type\", DPCONFIG_ALERT_BINARYSIGNAL,");
            sb.AppendLine($"    \"{Escape(bin.DpePath)}:_alert_hdl.._ok_range\", {(bin.AlarmOnTrue ? "FALSE" : "TRUE")},");
            sb.AppendLine($"    \"{Escape(bin.DpePath)}:_alert_hdl.._class\", \"{Escape(bin.AlertClass)}\",");
            sb.AppendLine($"    \"{Escape(bin.DpePath)}:_alert_hdl.._text0\", \"{Escape(bin.AlarmOnTrue ? bin.OkTextEn : bin.AlarmTextEn)}\",");
            sb.AppendLine($"    \"{Escape(bin.DpePath)}:_alert_hdl.._text1\", \"{Escape(bin.AlarmOnTrue ? bin.AlarmTextEn : bin.OkTextEn)}\",");
            sb.AppendLine($"    \"{Escape(bin.DpePath)}:_alert_hdl.._active\", {(bin.Active ? "TRUE" : "FALSE")});");
        }

        foreach (var a in analogAlerts)
        {
            var ranges = DplWriter.BuildAnalogRanges(a);
            string dpe = Escape(a.DpePath);
            sb.AppendLine($"  dpSetWait(\"{dpe}:_alert_hdl.._active\", FALSE);");
            sb.AppendLine($"  // Analog alert ranges for {a.DpePath}: LL={Fmt(a.LowLow)}, L={Fmt(a.Low)}, H={Fmt(a.High)}, HH={Fmt(a.HighHigh)}");
            sb.AppendLine("  dpSetWait(");
            sb.AppendLine($"    \"{dpe}:_alert_hdl.._type\", DPCONFIG_ALERT_NONBINARYSIGNAL,");

            for (int idx = 0; idx < ranges.Count; idx++)
            {
                var r = ranges[idx];
                int n = idx + 1;
                bool isLast = idx == ranges.Count - 1;
                sb.AppendLine($"    \"{dpe}:_alert_hdl.{n}._type\", DPDETAIL_RANGETYPE_MINMAX,");
                if (r.Lower.HasValue)
                    sb.AppendLine($"    \"{dpe}:_alert_hdl.{n}._l_limit\", {r.Lower.Value.ToString(CultureInfo.InvariantCulture)},");
                if (r.Upper.HasValue)
                    sb.AppendLine($"    \"{dpe}:_alert_hdl.{n}._u_limit\", {r.Upper.Value.ToString(CultureInfo.InvariantCulture)},");
                sb.AppendLine($"    \"{dpe}:_alert_hdl.{n}._l_incl\", TRUE,");
                sb.AppendLine($"    \"{dpe}:_alert_hdl.{n}._u_incl\", FALSE,");
                sb.AppendLine($"    \"{dpe}:_alert_hdl.{n}._ok_range\", {(r.IsOk ? "TRUE" : "FALSE")},");
                if (!string.IsNullOrWhiteSpace(r.AlertClass))
                    sb.AppendLine($"    \"{dpe}:_alert_hdl.{n}._class\", \"{Escape(r.AlertClass)}\",");
                sb.AppendLine($"    \"{dpe}:_alert_hdl.{n}._text\", \"{Escape(r.TextEn)}\"{(isLast ? ");" : ",")}");
            }

            if (a.Active)
                sb.AppendLine($"  dpSetWait(\"{dpe}:_alert_hdl.._active\", TRUE);");
        }
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void WriteConfigureArchives(StringBuilder sb, IReadOnlyList<ArchiveConfig> archives)
    {
        sb.AppendLine("void configureArchives()");
        sb.AppendLine("{");
        foreach (var arch in archives)
        {
            sb.AppendLine($"  dpSetWait(");
            sb.AppendLine($"    \"{Escape(arch.DpePath)}:_archive.._type\", DPCONFIG_DB_ARCHIVEINFO,");
            sb.AppendLine($"    \"{Escape(arch.DpePath)}:_archive.._archive\", {(arch.Active ? "TRUE" : "FALSE")},");
            sb.AppendLine($"    \"{Escape(arch.DpePath)}:_archive.1._type\", DPATTR_ARCH_PROC_VALARCH,");
            sb.AppendLine($"    \"{Escape(arch.DpePath)}:_archive.1._class\", \"{Escape(arch.ArchiveClass)}\",");
            sb.AppendLine($"    \"{Escape(arch.DpePath)}:_archive.1._smooth_type\", {(int)arch.SmoothMode},");
            sb.AppendLine($"    \"{Escape(arch.DpePath)}:_archive.1._std_tol\", {arch.Deadband.ToString(CultureInfo.InvariantCulture)});");
        }
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static string Fmt(double? val) => val.HasValue ? val.Value.ToString(CultureInfo.InvariantCulture) : "-";
    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
