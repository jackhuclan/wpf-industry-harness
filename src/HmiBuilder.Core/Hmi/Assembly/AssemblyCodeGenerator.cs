using System.Text;

namespace HmiBuilder.Core.Hmi.Assembly;

/// <summary>
/// 声明式装配代码生成器（决策 D2/D3/D18）：把 <see cref="AssemblySpec"/> 转成声明式 C# 装配代码。
///
/// 铁律（决策 D4/D9/D18/D25）：
///  - 生成的代码**零逻辑**（无分支、无循环、无表达式），只描述「用哪些插件 + 参数」；
///  - 不生成 UI 布局（界面由插件控件 + 宿主布局框架拼出，决策 D25）；
///  - 偏离模板即抛 <see cref="AssemblyGenerationException"/>（而非产出不可编译的代码）。
///
/// 生成产物是一个静态类，调用宿主装配 API（此处以占位形式生成 AddPlugin 声明，
/// 具体宿主 API 由阶段 3 装配引擎落地后接入）。
/// </summary>
public static class AssemblyCodeGenerator
{
    /// <summary>
    /// 生成声明式装配代码。
    /// </summary>
    /// <param name="spec">装配描述（须已通过 <see cref="AssemblyValidator.Validate"/> 校验）。</param>
    /// <returns>生成的 C# 源码文本。</returns>
    /// <exception cref="AssemblyGenerationException">当装配描述不合法时抛出。</exception>
    public static string Generate(AssemblySpec spec)
    {
        if (string.IsNullOrWhiteSpace(spec.AppName))
        {
            throw new AssemblyGenerationException("AppName 不能为空。");
        }
        if (spec.Plugins.Count == 0)
        {
            throw new AssemblyGenerationException("至少需要一个插件。");
        }

        var sb = new StringBuilder();
        sb.AppendLine("// 由装配引擎生成的声明式装配代码（零逻辑，勿手改）。");
        sb.AppendLine("// 来源 AssemblySpec：AppName = " + spec.AppName);
        sb.AppendLine();
        sb.AppendLine("using Hmi.Abstractions.Plugins;");
        sb.AppendLine();
        sb.AppendLine("namespace HmiBuilder.Generated;");
        sb.AppendLine();
        sb.AppendLine("/// <summary>装配清单：声明式描述用哪些插件及参数。</summary>");
        sb.AppendLine($"public static class {SanitizeIdentifier(spec.AppName)}Assembly");
        sb.AppendLine("{");
        sb.AppendLine("    /// <summary>本应用的界面模板标识（引用模板库，缺省为默认模板）。</summary>");
        sb.AppendLine("    public const string TemplateId = \"" + Escape(string.IsNullOrWhiteSpace(spec.TemplateId) ? string.Empty : spec.TemplateId) + "\";");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>返回本应用的插件装配清单。</summary>");
        sb.AppendLine("    public static IReadOnlyList<PluginAssemblyEntry> Entries => new[]");
        sb.AppendLine("    {");

        foreach (PluginSpec plugin in spec.Plugins)
        {
            sb.Append("        new PluginAssemblyEntry(\"")
              .Append(plugin.PluginId)
              .Append("\", new Dictionary<string, string>");

            if (plugin.Parameters.Count == 0)
            {
                sb.AppendLine("),");
                continue;
            }

            sb.AppendLine();
            sb.AppendLine("        {");
            foreach ((string key, string value) in plugin.Parameters)
            {
                sb.Append("            [\"")
                  .Append(Escape(key))
                  .Append("\"] = \"")
                  .Append(Escape(value))
                  .Append("\",")
                  .AppendLine();
            }
            sb.AppendLine("        }),");
        }

        sb.AppendLine("    };");
        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>清洗标识符，确保生成的类名合法（C# 标识符）。</summary>
    private static string SanitizeIdentifier(string name)
    {
        var chars = name.Where(char.IsLetterOrDigit).ToArray();
        string result = new(chars);
        if (result.Length == 0)
        {
            return "Generated";
        }
        if (!char.IsLetter(result[0]))
        {
            result = "App" + result;
        }
        return result;
    }

    /// <summary>转义字符串字面量中的引号与反斜杠。</summary>
    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"");
}

/// <summary>
/// 单个插件的装配条目（生成的代码引用此类型）。
/// </summary>
public sealed record PluginAssemblyEntry(string PluginId, IReadOnlyDictionary<string, string> Parameters);

/// <summary>
/// 装配代码生成异常：当装配描述不合法、无法生成可编译代码时抛出。
/// </summary>
public sealed class AssemblyGenerationException : Exception
{
    public AssemblyGenerationException(string message) : base(message)
    {
    }
}
