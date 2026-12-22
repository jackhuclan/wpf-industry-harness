namespace DshUiClone.Core.Hmi.Assembly;

/// <summary>
/// 客户项目打包器：从宿主骨架模板复制生成客户项目，集成插件，打包 exe。
///
/// 流程（决策：见 AGENTS.md §4 第 7 条 + 架构分离）：
///  1. 从 `templates/host-skeleton/` 复制宿主骨架到 `projects/{项目名称}/`；
///  2. 在该目录集成按客户需求开发的插件（dll 放入 plugins 子目录，或记录装配清单）；
///  3. `dotnet publish` 打包生成可执行 exe。
///
/// 铁律：
///  - 客户项目之间互不干扰（各自独立复制到独立目录）；
///  - 打包过程**绝不修改** `templates/host-skeleton/` 里的原始宿主骨架；
///  - 目标目录已存在时按 <see cref="ProjectWriteConflict"/> 策略处理。
/// </summary>
public sealed class ProjectPackager
{
    private readonly ProjectWriteOptions _options;

    public ProjectPackager(ProjectWriteOptions? options = null)
    {
        _options = options ?? new ProjectWriteOptions();
    }

    /// <summary>
    /// 从模板复制宿主骨架到客户项目目录。
    /// </summary>
    /// <param name="repoRoot">仓库根目录绝对路径（含 templates/ 和 projects/）。</param>
    /// <param name="projectName">客户项目名称（{项目名称} 占位符实际值）。</param>
    /// <returns>复制结果（目标目录 + 复制的文件清单）。</returns>
    /// <exception cref="ProjectWriteException">目标目录已存在且冲突策略为 Throw 时抛出。</exception>
    public ProjectCopyResult CopyTemplate(string repoRoot, string projectName)
    {
        string templateDir = Path.Combine(repoRoot, "templates", "host-skeleton");
        if (!Directory.Exists(templateDir))
        {
            throw new ProjectWriteException(
                $"宿主骨架模板不存在：{templateDir}。",
                templateDir,
                ProjectWriteErrorCode.WriteFailed);
        }

        string targetDir = ProjectPaths.GetProjectDirectory(repoRoot, projectName);

        if (Directory.Exists(targetDir))
        {
            if (_options.OnConflict == ProjectWriteConflict.Throw)
            {
                throw new ProjectWriteException(
                    $"目标项目目录已存在：{targetDir}。冲突策略为 Throw。",
                    targetDir,
                    ProjectWriteErrorCode.FileExists);
            }
            // Overwrite：先清空目标目录（不触碰模板）。
            Directory.Delete(targetDir, recursive: true);
        }

        var copied = new List<WrittenFile>();
        CopyDirectory(templateDir, targetDir, targetDir, copied);
        return new ProjectCopyResult(targetDir, copied);
    }

    /// <summary>递归复制目录（排除 bin/obj 等构建产物）。</summary>
    private static void CopyDirectory(string sourceDir, string targetDir, string targetRoot, List<WrittenFile> copied)
    {
        Directory.CreateDirectory(targetDir);

        foreach (string file in Directory.EnumerateFiles(sourceDir))
        {
            string fileName = Path.GetFileName(file);
            string relative = Path.GetRelativePath(targetRoot, Path.Combine(targetDir, fileName));
            string dest = Path.Combine(targetDir, fileName);
            File.Copy(file, dest, overwrite: true);
            copied.Add(new WrittenFile(relative, dest, new FileInfo(dest).Length));
        }

        foreach (string subDir in Directory.EnumerateDirectories(sourceDir))
        {
            string name = Path.GetFileName(subDir);
            // 跳过构建产物目录，保证模板复制结果干净。
            if (name is "bin" or "obj")
            {
                continue;
            }
            CopyDirectory(subDir, Path.Combine(targetDir, name), targetRoot, copied);
        }
    }
}

/// <summary>模板复制结果。</summary>
public sealed record ProjectCopyResult(string TargetDirectory, IReadOnlyList<WrittenFile> CopiedFiles)
{
    /// <summary>复制的文件总数。</summary>
    public int FileCount => CopiedFiles.Count;
}
