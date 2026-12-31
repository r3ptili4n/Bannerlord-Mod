using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.Json;
using System.Text.Encodings.Web;
var root = Path.GetFullPath(args[0]);
var game = Path.GetFullPath(args[1]);
var net = Path.GetFullPath(args[2]);
var mcm = Path.GetFullPath(args[3]);
var src = Path.Combine(root, "src");
var tool = Path.Combine(root, "tools", "ApiIndex");
var trees = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(@"\obj\")).OrderBy(x => x).Select(x => CSharpSyntaxTree.ParseText(File.ReadAllText(x), new CSharpParseOptions(LanguageVersion.CSharp10), path: Path.GetRelativePath(src, x))).ToArray();
var refs = Directory.GetFiles(net, "*.dll").Where(x => !x.Contains("EnterpriseServices.")).Concat(Directory.GetFiles(net + "/Facades", "*.dll")).Concat(Directory.GetFiles(game + "/bin/Win64_Shipping_Client", "TaleWorlds.*.dll").Where(x => !x.EndsWith("TaleWorlds.Native.dll"))).Append(mcm).Select(x => MetadataReference.CreateFromFile(x));
var c = CSharpCompilation.Create("SoldierBehaviorTweaks", trees, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, platform: Platform.X64, nullableContextOptions: NullableContextOptions.Enable));
var errors = c.GetDiagnostics().Where(x => x.Severity == DiagnosticSeverity.Error).ToArray();
Console.WriteLine($"files {trees.Length} lines {trees.Sum(t => File.ReadAllLines(Path.Combine(src, t.FilePath)).Length)} errors {errors.Length}");
if (errors.Any()) { foreach (var e in errors.Take(5)) Console.WriteLine(e); Environment.Exit(1); }
var symbols = new SortedSet<string>(); var enums = new SortedSet<string>(); var methods = new SortedSet<string>();
var fmt = SymbolDisplayFormat.CSharpErrorMessageFormat.WithMemberOptions(SymbolDisplayMemberOptions.IncludeContainingType | SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeType).WithParameterOptions(SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeParamsRefOut | SymbolDisplayParameterOptions.IncludeDefaultValue);
foreach (var t in trees)
{
    var sm = c.GetSemanticModel(t);
    foreach (var node in t.GetRoot().DescendantNodes())
    {
        int ln = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        var fun = node.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault();
        string owner = fun == null ? "" : sm.GetDeclaredSymbol(fun)?.Name ?? "(field)";
        if (node is BaseMethodDeclarationSyntax or PropertyDeclarationSyntax) methods.Add($"{t.FilePath}\t{ln}\t{sm.GetDeclaredSymbol(node)?.ToDisplayString(fmt)}");
        ISymbol? s = node switch
        {
            SimpleNameSyntax or ObjectCreationExpressionSyntax or ElementAccessExpressionSyntax or AttributeSyntax => sm.GetSymbolInfo(node).Symbol,
            MethodDeclarationSyntax md => (sm.GetDeclaredSymbol(md) as IMethodSymbol)?.OverriddenMethod,
            PropertyDeclarationSyntax pd => (sm.GetDeclaredSymbol(pd) as IPropertySymbol)?.OverriddenProperty,
            _ => null
        };
        if (s is INamedTypeSymbol ty && ty.TypeKind == TypeKind.Enum && ty.ContainingNamespace.ToDisplayString().StartsWith("TaleWorlds", StringComparison.Ordinal))
            foreach (var f in ty.GetMembers().OfType<IFieldSymbol>().Where(x => x.HasConstantValue)) enums.Add($"{ty}\t{f.ConstantValue}\t{f.Name}");
        if (s == null || s is not (IMethodSymbol or IFieldSymbol or IPropertySymbol or IEventSymbol or INamedTypeSymbol)) continue;
        var a = s.ContainingAssembly?.Name ?? "";
        if (!(a.StartsWith("TaleWorlds.") || a == "MCMv5" || a == "SoldierBehaviorTweaks")) continue;
        string sig = s.ToDisplayString(fmt);
        symbols.Add($"{t.FilePath}\t{ln}\t{owner}\t{a}\t{s.Kind}\t{sig}");
    }
}
foreach (var e in new[] { "TaleWorlds.Core.BattleSideEnum", "TaleWorlds.MountAndBlade.Agent+HandIndex", "TaleWorlds.MountAndBlade.Agent+UsageDirection", "TaleWorlds.MountAndBlade.Agent+AIScriptedFrameFlags", "TaleWorlds.Library.Debug+DebugColor" })
{
    var et = c.GetTypeByMetadataName(e);
    if (et != null) foreach (var f in et.GetMembers().OfType<IFieldSymbol>().Where(x => x.HasConstantValue)) enums.Add($"{et}\t{f.ConstantValue}\t{f.Name}");
}

var rows = new List<object[]>();
var external = new HashSet<string>();
foreach (var symbol in symbols)
{
    var f = symbol.Split('\t');
    var category = f[3] switch { "MCMv5" => "MCM", "SoldierBehaviorTweaks" => "内部", _ => "游戏" };
    if (category == "内部" && f[4] is not ("Method" or "Event" or "Property")) continue;
    if (category != "内部") external.Add(f[5]);
    rows.Add([category, f[0], int.Parse(f[1]), f[2], f[4], f[5]]);
}
foreach (var method in methods)
{
    var f = method.Split('\t');
    rows.Add(["声明", f[0], int.Parse(f[1]), "", "成员", f[2]]);
}
foreach (var item in enums)
{
    var f = item.Split('\t');
    // Keep 64-bit flag values exact in JavaScript. Only source line numbers are Int32.
    rows.Add(["枚举", "", f[1], f[0].Split('.').Last(), "枚举值", $"{f[0]}.{f[2]} = {f[1]}"]);
}
var files = trees.ToDictionary(t => t.FilePath, t => File.ReadAllLines(Path.Combine(src, t.FilePath)));
foreach (var pair in files) rows.Add(["文件", pair.Key, 1, "", "C#", $"{pair.Key} · {pair.Value.Length} 行"]);
var data = rows.OrderBy(r => (string)r[1]).ThenBy(r => Convert.ToDecimal(r[2])).ThenBy(r => (string)r[4]);
var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
string Json(object x) => JsonSerializer.Serialize(x, options).Replace("<", @"\u003c");
var html = File.ReadAllText(Path.Combine(tool, "template.html"))
 .Replace("__MCM__", System.Reflection.AssemblyName.GetAssemblyName(mcm).Version!.ToString(3))
 .Replace("__FILES__", files.Count.ToString())
 .Replace("__LINES__", files.Values.Sum(lines => lines.Length).ToString())
 .Replace("__EXT__", external.Count.ToString())
 .Replace("__DATA__", Json(data)).Replace("__SRC__", Json(files));
Directory.CreateDirectory(Path.Combine(root, "docs"));
File.WriteAllText(Path.Combine(root, "docs", "SBT-157-API.html"), html);
Console.WriteLine($"{external.Count} external signatures / {rows.Count} rows");
