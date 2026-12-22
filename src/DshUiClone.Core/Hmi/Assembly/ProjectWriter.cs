using System.Text;

namespace DshUiClone.Core.Hmi.Assembly;

/// <summary>
/// 项目落盘器：把生成的装配内容（装配代码 + 工程文件 + 配置）实际写入磁盘，
/// 落到 `projects/{项目名称}/` 目录，使项目可在文件系统中直接访问和打开。
///
/// 处理四类异常（决策：见 AGENTS.md §4 第 7 条 + 落盘可靠性）：
///  1. 目标目录不存在 → 自动创建；
///  2. 文件已存在 / 内容冲突 → 按 <see cref="ProjectWriteOptions"/> 的冲突策略处理；
///  3. 写入权限不足 → 抛出 <see cref="ProjectWriteException"/>（含具体文件与原因）；
///  4. 写入失败（IO 异常）→ 抛出 <see cref="ProjectWriteException"/>（含具体文件与原因）。
/// </summary>
public sealed class ProjectWriter
{
    private readonly ProjectWriteOptions _options;

    public ProjectWriter(ProjectWriteOptions? options = null)
    {
        _options = options ?? new ProjectWriteOptions();
    }

    /// <summary>
    /// 将装配项目落盘。
    /// </summary>
    /// <param name="repoRoot">仓库根目录绝对路径。</param>
    /// <param name="spec">装配描述。</param>
    /// <param name="assemblyCode">装配代码文本（由 <see cref="AssemblyCodeGenerator.Generate"/> 产出）。</param>
    /// <returns>写入结果（每个文件相对路径 + 绝对路径 + 字节数）。</returns>
    /// <exception cref="ProjectWriteException">权限不足或写入失败时抛出。</exception>
    public ProjectWriteResult Write(string repoRoot, AssemblySpec spec, string assemblyCode)
    {
        if (string.IsNullOrWhiteSpace(repoRoot))
        {
            throw new ArgumentException("repoRoot 不能为空。", nameof(repoRoot));
        }
        if (string.IsNullOrWhiteSpace(spec.AppName))
        {
            throw new AssemblyGenerationException("AppName 不能为空。");
        }

        string projectDir = ProjectPaths.GetProjectDirectory(repoRoot, spec.AppName);
        string safeName = Path.GetFileName(projectDir);

        // 1. 目标目录不存在 → 自动创建。
        Directory.CreateDirectory(projectDir);

        // 2. 组装要写入的文件：工程文件 + 装配代码 + 装配快照。
        // 说明：落盘的是「装配内容」——AppAssembly.cs 为声明式装配清单（供宿主加载），
        // assembly-spec.json 为可复用装配包资产（决策 Q22）；.csproj 记录项目骨架。
        var files = new List<(string RelativePath, string Content)>
        {
            ($"{safeName}.csproj", BuildCsproj(safeName)),
            ("AppAssembly.cs", assemblyCode),
            ("assembly-spec.json", SerializeSpec(spec)),
        };

        var written = new List<WrittenFile>();
        foreach ((string relativePath, string content) in files)
        {
            string absolutePath = Path.Combine(projectDir, relativePath);

            // 文件已存在 → 冲突策略。
            if (File.Exists(absolutePath))
            {
                if (_options.OnConflict == ProjectWriteConflict.Throw)
                {
                    throw new ProjectWriteException(
                        $"文件已存在：{absolutePath}。冲突策略为 Throw。",
                        absolutePath,
                        ProjectWriteErrorCode.FileExists);
                }
                // Overwrite：允许覆盖，继续。
            }

            // 3/4. 权限不足 / 写入失败 → 统一捕获并抛出可定位的异常。
            try
            {
                // 确保父目录存在（相对路径可能含子目录）。
                string? parent = Path.GetDirectoryName(absolutePath);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }
                File.WriteAllText(absolutePath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new ProjectWriteException(
                    $"写入权限不足：{absolutePath}。{ex.Message}",
                    absolutePath,
                    ProjectWriteErrorCode.Unauthorized,
                    ex);
            }
            catch (IOException ex)
            {
                throw new ProjectWriteException(
                    $"写入失败：{absolutePath}。{ex.Message}",
                    absolutePath,
                    ProjectWriteErrorCode.WriteFailed,
                    ex);
            }

            long bytes = new FileInfo(absolutePath).Length;
            written.Add(new WrittenFile(relativePath, absolutePath, bytes));
        }

        return new ProjectWriteResult(projectDir, written);
    }

    /// <summary>生成工程文件内容（引用核心库 + 依赖注入）。</summary>
    private static string BuildCsproj(string projectName)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<Project Sdk=\"Microsoft.NET.Sdk\">");
        sb.AppendLine("  <PropertyGroup>");
        sb.AppendLine("    <OutputType>Exe</OutputType>");
        sb.AppendLine($"    <RootNamespace>{projectName}</RootNamespace>");
        sb.AppendLine($"    <AssemblyName>{projectName}</AssemblyName>");
        sb.AppendLine("  </PropertyGroup>");
        sb.AppendLine("  <ItemGroup>");
        sb.AppendLine("    <PackageReference Include=\"Microsoft.Extensions.DependencyInjection\" />");
        sb.AppendLine("  </ItemGroup>");
        sb.AppendLine("</Project>");
        return sb.ToString();
    }

    /// <summary>序列化装配描述为 JSON 快照（可复用的装配包资产，决策 Q22）。</summary>
    private static string SerializeSpec(AssemblySpec spec) =>
        System.Text.Json.JsonSerializer.Serialize(spec, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        });
}

/// <summary>写入冲突策略。</summary>
public enum ProjectWriteConflict
{
    /// <summary>目标文件已存在时抛出异常（默认，保护已有内容）。</summary>
    Throw,

    /// <summary>目标文件已存在时覆盖。</summary>
    Overwrite,
}

/// <summary>项目写入选项。</summary>
public sealed record ProjectWriteOptions(ProjectWriteConflict OnConflict = ProjectWriteConflict.Throw);

/// <summary>单个已写入文件。</summary>
public sealed record WrittenFile(string RelativePath, string AbsolutePath, long Bytes);

/// <summary>项目落盘结果。</summary>
public sealed record ProjectWriteResult(string ProjectDirectory, IReadOnlyList<WrittenFile> Files)
{
    /// <summary>已写入文件总数。</summary>
    public int FileCount => Files.Count;

    /// <summary>已写入总字节数。</summary>
    public long TotalBytes => Files.Sum(f => f.Bytes);
}

/// <summary>项目写入错误码。</summary>
public enum ProjectWriteErrorCode
{
    FileExists,
    Unauthorized,
    WriteFailed,
}

/// <summary>项目落盘异常：带具体文件路径与错误码，便于定位。</summary>
public sealed class ProjectWriteException : Exception
{
    public ProjectWriteException(string message, string filePath, ProjectWriteErrorCode code, Exception? inner = null)
        : base(message, inner)
    {
        FilePath = filePath;
        Code = code;
    }

    /// <summary>出问题的文件绝对路径。</summary>
    public string FilePath { get; }

    /// <summary>错误码。</summary>
    public ProjectWriteErrorCode Code { get; }
}
