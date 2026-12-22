namespace HmiBuilder.Core.Hmi.Assembly;

/// <summary>
/// 生成项目的路径约定（决策：目录规则统一写入 AGENTS.md）。
///
/// 铁律：
///  - 所有「生成/装配出来的上位机项目」一律放在仓库根目录下的 `projects/{项目名称}/` 目录；
///  - 每个项目目录内含 `output/{版本}/` 子目录，存放该项目完成装配并编译后生成的产物；
///  - `{项目名称}`、`{版本}` 均为占位符，分别指代实际项目名与产出版本号；
///  - **绝不写入或注册到 `HmiBuilder.slnx`**（宿主解决方案只包含框架工程，不含生成产物）；
///  - `projects/` 目录是产物输出目录，已加入 .gitignore，不入库。
/// </summary>
public static class ProjectPaths
{
    /// <summary>生成项目根目录名（相对仓库根）。</summary>
    public const string ProjectsRootName = "projects";

    /// <summary>编译产物子目录名（相对项目目录）。</summary>
    public const string OutputDirectoryName = "output";

    /// <summary>
    /// 计算某项目的输出目录绝对路径。
    /// </summary>
    /// <param name="repoRoot">仓库根目录绝对路径。</param>
    /// <param name="projectName">项目名称（会被清理为合法目录名）。</param>
    public static string GetProjectDirectory(string repoRoot, string projectName)
    {
        string safe = SanitizeDirectoryName(projectName);
        return Path.Combine(repoRoot, ProjectsRootName, safe);
    }

    /// <summary>
    /// 计算某项目工程文件（.csproj）的绝对路径。
    /// </summary>
    public static string GetProjectFilePath(string repoRoot, string projectName)
    {
        string safe = SanitizeDirectoryName(projectName);
        return Path.Combine(repoRoot, ProjectsRootName, safe, $"{safe}.csproj");
    }

    /// <summary>
    /// 计算某项目某版本的编译产物目录绝对路径：`projects/{项目名称}/output/{版本}/`。
    /// </summary>
    /// <param name="repoRoot">仓库根目录绝对路径。</param>
    /// <param name="projectName">项目名称（占位符 {项目名称} 的实际值）。</param>
    /// <param name="version">版本号（占位符 {版本} 的实际值，如 1.0.0）。</param>
    public static string GetOutputDirectory(string repoRoot, string projectName, string version)
    {
        string safeProject = SanitizeDirectoryName(projectName);
        string safeVersion = SanitizeDirectoryName(version);
        return Path.Combine(repoRoot, ProjectsRootName, safeProject, OutputDirectoryName, safeVersion);
    }

    /// <summary>清理项目名为合法目录名（去非法字符、空则回退）。</summary>
    private static string SanitizeDirectoryName(string projectName)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var chars = projectName.Where(c => !invalid.Contains(c) && c != ' ').ToArray();
        string result = new(chars);
        if (result.Length == 0)
        {
            return "generated-app";
        }
        return result;
    }
}
