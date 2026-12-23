#!/usr/bin/env python3
"""确定性生成上位机 SCADA 项目并构建为可运行 exe。

该脚本把「需求 → 装配描述 → 骨架复制 → 插件集成 → 编译/发布」这条链路固化，
与 Hmi.Abstractions.Assembly 的 ProjectPaths / ProjectPackager / AssemblyCodeGenerator
保持同一套路径与产物约定。LLM 只负责填 schema（本脚本的 --plugins 参数），
不生成业务逻辑代码；生成产物是「宿主骨架 + 外部插件包引用 + 声明式装配清单」。

目录布局（按项目名称隔离，源码与产物分离）：
    projects/{项目名称}/
      ├── source/            复制的模板源码 + 装配清单（Host.csproj / AppAssembly.cs / assembly-spec.json）
      │     └── bin,obj/     构建中间产物（dotnet 在 source/ 内执行）
      └── output/{版本}/     发布的 exe 与依赖 dll（publish -o 指向此处）
  - source/ 与 output/ 互不覆盖；不同项目独占 projects/{项目名称}/ 子目录。
  - 所有目录不存在时自动创建；复制采用幂等覆盖，绝不删除整目录（避免误删其他项目文件）。

用法：
    python generate_scada_project.py \
        --repo-root <仓库根绝对路径> \
        --project-name PumpScada \
        --version 1.0.0 \
        --template-id scada-default \
        --plugins hmi.driver.modbus-tcp,hmi.logic.alarm-engine,hmi.ui.trend-chart \
        --plugin-version 0.1.0 \
        --app-title "智慧加压站 SCADA 监控系统" \
        [--skip-publish]

退出码：0 成功；非 0 失败（错误信息写 stderr）。
成功时向 stdout 打印一行 JSON（ensure_ascii=False），含项目目录/exe 路径/构建结果。
"""

from __future__ import annotations

import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path

# 需求关键词 → 插件 ID 的确定性映射（与 HmiBuilder.Core.Skills.ScadaSkill 的意图一致）。
# 仅做「能力选择」，不生成任何业务逻辑代码。
INTENT_PLUGIN_MAP: dict[str, str] = {
    "modbus": "hmi.driver.modbus-tcp",
    "modbus-tcp": "hmi.driver.modbus-tcp",
    "modbus-rtu": "hmi.driver.modbus-rtu",
    "opc-ua": "hmi.driver.opc-ua",
    "s7": "hmi.driver.s7",
    "alarm": "hmi.logic.alarm-engine",
    "alarm-engine": "hmi.logic.alarm-engine",
    "trend": "hmi.ui.trend-chart",
    "trend-chart": "hmi.ui.trend-chart",
}

# 白名单：仅允许把这些通用能力插件装配进客户项目（防止任意包名注入）。
ALLOWED_PLUGINS: set[str] = {
    "hmi.driver.modbus-tcp",
    "hmi.logic.alarm-engine",
    "hmi.ui.trend-chart",
}


def safe_dir_name(name: str) -> str:
    """清理项目名为合法目录名（对齐 ProjectPaths.SanitizeDirectoryName）。"""
    chars = "".join(c for c in name if c.isprintable() and c not in '\\/:*?"<>|' and c != " ")
    return chars or "generated-app"


def identifier(name: str) -> str:
    """清洗为 C# 标识符（对齐 AssemblyCodeGenerator.SanitizeIdentifier）。"""
    chars = "".join(c for c in name if c.isalnum())
    if not chars:
        return "Generated"
    if not chars[0].isalpha():
        chars = "App" + chars
    return chars


def cs_escape(value: str) -> str:
    return value.replace("\\", "\\\\").replace('"', '\\"')


def copy_skeleton(template_dir: Path, target_dir: Path) -> list[str]:
    """从宿主骨架复制到项目源码目录（projects/{名称}/source/），排除 bin/obj。"""
    if not template_dir.is_dir():
        raise FileNotFoundError(f"宿主骨架不存在：{template_dir}")
    # 幂等覆盖：不删除整目录（避免批量删除风险及误删其他项目文件），仅覆盖骨架源文件；
    # target_dir 外的 output/ 等目录不受影响；bin/obj 由 dotnet 增量构建自行更新。
    target_dir.mkdir(parents=True, exist_ok=True)
    copied: list[str] = []
    for src in template_dir.rglob("*"):
        rel = src.relative_to(template_dir)
        if any(part in ("bin", "obj") for part in rel.parts):
            continue
        dst = target_dir / rel
        if src.is_dir():
            dst.mkdir(parents=True, exist_ok=True)
        else:
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src, dst)
            copied.append(rel.as_posix())
    return copied


def render_csproj(plugin_ids: list[str], plugin_version: str, assembly_name: str) -> str:
    """生成工程文件：宿主骨架 + 插件包引用（CPM 下本地补 PackageVersion）。"""
    plugin_refs = "\n".join(
        f"    <PackageReference Include=\"{pid}\" />" for pid in plugin_ids
    )
    plugin_versions = "\n".join(
        f"    <PackageVersion Include=\"{pid}\" Version=\"{plugin_version}\" />"
        for pid in plugin_ids
    )
    return f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <RootNamespace>HmiBuilder.Host</RootNamespace>
    <AssemblyName>{assembly_name}</AssemblyName>
    <AvaloniaUseCompiledBindingsByDefault>true</AvaloniaUseCompiledBindingsByDefault>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Avalonia" />
    <PackageReference Include="Avalonia.Desktop" />
    <PackageReference Include="Avalonia.Themes.Fluent" />
    <PackageReference Include="Avalonia.Fonts.Inter" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" />
    <!-- 运行时契约（Contracts/Bus/Plugins）由 Hmi.Abstractions NuGet 包提供，零内嵌。 -->
    <PackageReference Include="Hmi.Abstractions" />
    <!-- 客户项目所需插件：装配清单声明的能力，从私有源拉包。 -->
{plugin_refs}
  </ItemGroup>
  <!-- 插件包版本：根 Directory.Packages.props 未声明，本地补齐以满足 CPM。 -->
  <ItemGroup>
{plugin_versions}
  </ItemGroup>
</Project>
"""


def render_assembly_code(app_name: str, template_id: str, plugin_ids: list[str]) -> str:
    """生成声明式装配清单（零逻辑；对应 AssemblyCodeGenerator.Generate）。"""
    lines = [
        "// 由 scadaskill 生成的声明式装配代码（零逻辑，勿手改）。",
        f"// 来源：SCADA 需求 → 装配描述；AppName = {app_name}",
        "",
        "using System.Collections.Generic;",
        "",
        "namespace HmiBuilder.Generated;",
        "",
        "/// <summary>装配清单条目：插件 ID + 装配参数（纯数据，零逻辑）。</summary>",
        "/// <remarks>自包含定义，避免依赖宿主 NuGet 包的 Assembly 命名空间版本。</remarks>",
        "public sealed record PluginAssemblyEntry(string PluginId, IReadOnlyDictionary<string, string> Parameters);",
        "",
        "/// <summary>装配清单：声明式描述用哪些插件及参数。</summary>",
        f"public static class {identifier(app_name)}Assembly",
        "{",
        "    /// <summary>本应用的界面模板标识（引用模板库）。</summary>",
        f'    public const string TemplateId = "{cs_escape(template_id)}";',
        "",
        "    /// <summary>返回本应用的插件装配清单。</summary>",
        "    public static IReadOnlyList<PluginAssemblyEntry> Entries => new[]",
        "    {",
    ]
    for pid in plugin_ids:
        lines.append(f'        new PluginAssemblyEntry("{cs_escape(pid)}", new Dictionary<string, string>()),')
    lines += ["    };", "}", ""]
    return "\n".join(lines)


def render_spec_json(app_name: str, template_id: str, plugin_ids: list[str], app_title: str, version: str) -> dict:
    """生成装配描述快照（assembly-spec.json，可复用的装配包资产）。"""
    return {
        "appName": app_name,
        "appTitle": app_title,
        "version": version,
        "templateId": template_id,
        "plugins": [{"pluginId": pid, "parameters": {}} for pid in plugin_ids],
    }


def run(cmd: list[str], cwd: Path) -> tuple[int, str]:
    """执行子进程，返回 (退出码, 合并输出)。"""
    proc = subprocess.run(cmd, cwd=str(cwd), capture_output=True, text=True, encoding="utf-8", errors="replace")
    return proc.returncode, (proc.stdout or "") + (proc.stderr or "")


def main() -> int:
    ap = argparse.ArgumentParser(description="确定性生成上位机 SCADA 项目并构建 exe")
    ap.add_argument("--repo-root", required=True, help="仓库根目录绝对路径")
    ap.add_argument("--project-name", default="PumpScada", help="项目名称（占位符 {项目名称} 的实际值）")
    ap.add_argument("--version", default="1.0.0", help="产物版本号（占位符 {版本} 的实际值）")
    ap.add_argument("--template-id", default="scada-default", help="界面模板标识")
    ap.add_argument("--plugins", required=True, help="逗号分隔的插件 ID 列表")
    ap.add_argument("--plugin-version", default="0.1.0", help="插件包版本")
    ap.add_argument("--app-title", default="智慧加压站 SCADA 监控系统", help="应用标题（写入装配快照）")
    ap.add_argument("--skip-publish", action="store_true", help="仅 build，不 publish")
    args = ap.parse_args()

    repo_root = Path(args.repo_root).resolve()
    template_dir = repo_root / "templates" / "host-skeleton"
    project_name = args.project_name
    safe_name = safe_dir_name(project_name)
    # 目录布局：projects/{项目名称}/source/（模板源码）+ output/{版本}/（发布产物）。
    # 源码与产物分离，不同项目按安全名称各自独占子目录，互不覆盖。
    project_dir = repo_root / "projects" / safe_name
    source_dir = project_dir / "source"
    output_dir = project_dir / "output" / safe_dir_name(args.version)

    plugin_ids = [p.strip() for p in args.plugins.split(",") if p.strip()]
    if not plugin_ids:
        print("错误：--plugins 至少一个插件。", file=sys.stderr)
        return 2
    unknown = [p for p in plugin_ids if p not in ALLOWED_PLUGINS]
    if unknown:
        print(f"错误：插件不在白名单：{unknown}。允许：{sorted(ALLOWED_PLUGINS)}", file=sys.stderr)
        return 2

    try:
        # 目录不存在自动创建；复制仅覆盖 source/ 内骨架文件，不触碰 project_dir 下其他内容。
        copied = copy_skeleton(template_dir, source_dir)
        # 骨架工程固定叫 Host.csproj，装配内容与产物沿用其 AssemblyName=HmiBuilder.Host。
        csproj = source_dir / "Host.csproj"
        csproj.write_text(render_csproj(plugin_ids, args.plugin_version, "HmiBuilder.Host"), encoding="utf-8")

        (source_dir / "AppAssembly.cs").write_text(
            render_assembly_code(project_name, args.template_id, plugin_ids), encoding="utf-8"
        )
        spec = render_spec_json(project_name, args.template_id, plugin_ids, args.app_title, args.version)
        (source_dir / "assembly-spec.json").write_text(
            json.dumps(spec, ensure_ascii=False, indent=2), encoding="utf-8"
        )

        # restore → build → publish：全部在 source/ 内执行，-o 用绝对路径指向 output/{版本}/。
        code, out = run(["dotnet", "restore", "Host.csproj", "--nologo"], source_dir)
        if code != 0:
            print(f"restore 失败：\n{out}", file=sys.stderr)
            return 3
        code, out = run(["dotnet", "build", "Host.csproj", "-c", "Release", "--no-restore", "--nologo"], source_dir)
        if code != 0:
            print(f"build 失败：\n{out}", file=sys.stderr)
            return 4

        exe_path: str | None = None
        if not args.skip_publish:
            output_dir.mkdir(parents=True, exist_ok=True)
            code, out = run(
                ["dotnet", "publish", "Host.csproj", "-c", "Release", "--no-restore", "--nologo", "-o", str(output_dir)],
                source_dir,
            )
            if code != 0:
                print(f"publish 失败：\n{out}", file=sys.stderr)
                return 5
            exes = sorted(output_dir.glob("*.exe"))
            if not exes:
                print(f"publish 成功但未找到 exe：{output_dir}", file=sys.stderr)
                return 6
            exe_path = str(exes[0].resolve())

        result = {
            "success": True,
            "projectName": project_name,
            "projectDir": str(project_dir.resolve()),
            "sourceDir": str(source_dir.resolve()),
            "csproj": str(csproj.resolve()),
            "version": args.version,
            "plugins": plugin_ids,
            "copiedFiles": len(copied) + 3,
            "exePath": exe_path,
            "outputDir": str(output_dir.resolve()) if not args.skip_publish else None,
            "build": "Release / 0 error",
        }
        print(json.dumps(result, ensure_ascii=False))
        return 0
    except Exception as exc:  # noqa: BLE001 - 顶层兜底，输出可定位错误
        print(f"生成失败：{exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
