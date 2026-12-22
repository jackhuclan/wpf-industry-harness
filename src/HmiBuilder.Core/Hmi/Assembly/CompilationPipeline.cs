using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace HmiBuilder.Core.Hmi.Assembly;

/// <summary>
/// 编译流水线（决策 D4/D22）：对生成的应用工程执行 `dotnet restore/build`，
/// 并解析编译输出，失败时**自动定位到具体错误**（文件 + 行 + 错误码），而非靠 LLM 猜测。
///
/// 这是「架构约束保证可编译」的兜底机制：生成的代码一旦偏离模板，这里能精确指出问题，
/// 供上层（阶段 3 的装配引擎）据此重试或回报，而不是把不可编译的产物交付给客户。
/// </summary>
public static class CompilationPipeline
{
    /// <summary>MSBuild 错误/警告输出行：`文件(行,列): error 错误码: 消息`。</summary>
    private static readonly Regex DiagnosticLine = new(
        @"^(?<file>[^:]+)\((?<line>\d+),(?<col>\d+)\):\s*(?<severity>error|warning)\s*(?<code>[A-Z0-9]+):\s*(?<message>.*)$",
        RegexOptions.Compiled);

    /// <summary>
    /// 构建一个 .NET 工程。
    /// </summary>
    /// <param name="projectPath">工程文件（.csproj）绝对路径。</param>
    /// <param name="configuration">构建配置（Debug/Release）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>构建结果：是否成功 + 诊断信息列表。</returns>
    public static async Task<BuildResult> BuildAsync(string projectPath, string configuration = "Debug", CancellationToken cancellationToken = default)
    {
        if (!File.Exists(projectPath))
        {
            return new BuildResult(false, [new BuildDiagnostic(BuildSeverity.Error, "FILE_NOT_FOUND", projectPath, 0, 0, $"工程文件不存在：{projectPath}")]);
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        int exitCode = await RunDotnetAsync(
            $"build \"{projectPath}\" -c {configuration} --nologo",
            stdout,
            stderr,
            cancellationToken);

        List<BuildDiagnostic> diagnostics = ParseDiagnostics(stdout.ToString(), stderr.ToString());

        if (exitCode != 0 && diagnostics.Count == 0)
        {
            // 非零退出但没有解析到具体诊断：把 stderr 兜底为一条错误。
            diagnostics.Add(new BuildDiagnostic(BuildSeverity.Error, "BUILD_FAILED", projectPath, 0, 0, stderr.ToString().Trim()));
        }

        return new BuildResult(exitCode == 0, diagnostics);
    }

    /// <summary>启动 dotnet 进程执行命令，收集输出。</summary>
    private static async Task<int> RunDotnetAsync(
        string arguments,
        StringBuilder stdout,
        StringBuilder stderr,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) stdout.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderr.AppendLine(e.Data); };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // 进程可能已退出。
            }
            throw;
        }

        return process.ExitCode;
    }

    /// <summary>从构建输出解析 MSBuild 诊断行。</summary>
    private static List<BuildDiagnostic> ParseDiagnostics(string stdout, string stderr)
    {
        var diagnostics = new List<BuildDiagnostic>();
        foreach (string line in (stdout + "\n" + stderr).Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            Match match = DiagnosticLine.Match(trimmed);
            if (!match.Success)
            {
                continue;
            }

            string file = match.Groups["file"].Value;
            int lineNo = int.TryParse(match.Groups["line"].Value, out int l) ? l : 0;
            int col = int.TryParse(match.Groups["col"].Value, out int c) ? c : 0;
            string code = match.Groups["code"].Value;
            string message = match.Groups["message"].Value.Trim();
            var severity = match.Groups["severity"].Value == "error" ? BuildSeverity.Error : BuildSeverity.Warning;

            diagnostics.Add(new BuildDiagnostic(severity, code, file, lineNo, col, message));
        }

        return diagnostics;
    }
}

/// <summary>构建结果。</summary>
public sealed record BuildResult(bool Success, IReadOnlyList<BuildDiagnostic> Diagnostics)
{
    /// <summary>错误列表（不含警告）。</summary>
    public IReadOnlyList<BuildDiagnostic> Errors => Diagnostics.Where(d => d.Severity == BuildSeverity.Error).ToList();

    /// <summary>警告列表。</summary>
    public IReadOnlyList<BuildDiagnostic> Warnings => Diagnostics.Where(d => d.Severity == BuildSeverity.Warning).ToList();
}

/// <summary>单条构建诊断信息。</summary>
public sealed record BuildDiagnostic(BuildSeverity Severity, string Code, string File, int Line, int Column, string Message);

/// <summary>构建诊断严重级别。</summary>
public enum BuildSeverity
{
    Error,
    Warning,
}
