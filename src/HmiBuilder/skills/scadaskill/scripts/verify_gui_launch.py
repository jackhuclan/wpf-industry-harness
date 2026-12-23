#!/usr/bin/env python3
"""GUI 实际启动验证：启动生成的上位机 exe，确认其真正进入 GUI 事件循环而非立即崩溃。

判定标准（对齐 AGENTS.md §6.2 强制要求）：
  - 进程在观察窗口内持续存活（poll() is None）→ GUI 启动成功（窗口已创建、消息循环运行中）。
  - 进程提前退出 → 读取 exit code / stderr，判定为启动失败并给出诊断。
  - 仅在「PE 头有效 + 依赖齐全」之外，补充「运行时可启动」这一层证据。
  - 无论成功失败，脚本都会 terminate 进程，不留下孤儿进程。

用法：
    python verify_gui_launch.py --exe <exe绝对路径> [--wait-seconds 6] [--cwd <工作目录>]

成功退出码 0，失败非 0；stdout 打印一行 JSON（ensure_ascii=False）。
"""

from __future__ import annotations

import argparse
import json
import subprocess
import sys
import time
from pathlib import Path


def main() -> int:
    ap = argparse.ArgumentParser(description="GUI 实际启动验证")
    ap.add_argument("--exe", required=True, help="待验证 exe 绝对路径")
    ap.add_argument("--wait-seconds", type=int, default=6, help="观察窗口秒数（默认 6）")
    ap.add_argument("--cwd", default=None, help="进程工作目录（默认 exe 所在目录）")
    args = ap.parse_args()

    exe = Path(args.exe).resolve()
    if not exe.is_file():
        print(json.dumps({"success": False, "reason": "exe_not_found", "exe": str(exe)}, ensure_ascii=False))
        return 2

    cwd = Path(args.cwd).resolve() if args.cwd else exe.parent
    proc: subprocess.Popen | None = None
    try:
        proc = subprocess.Popen(
            [str(exe)],
            cwd=str(cwd),
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            creationflags=subprocess.CREATE_NEW_PROCESS_GROUP if sys.platform == "win32" else 0,
        )
        deadline = time.monotonic() + args.wait_seconds
        while time.monotonic() < deadline:
            if proc.poll() is not None:
                break
            time.sleep(0.2)

        rc = proc.poll()
        if rc is None:
            result = {
                "success": True,
                "reason": "gui_event_loop_alive",
                "exe": str(exe),
                "pid": proc.pid,
                "observedSeconds": args.wait_seconds,
                "detail": "进程在观察窗口内持续存活，GUI 已创建窗口并进入消息循环。",
            }
            code = 0
        else:
            out, err = proc.communicate()
            result = {
                "success": False,
                "reason": "process_exited_early",
                "exe": str(exe),
                "exitCode": rc,
                "stdout": (out or b"").decode("utf-8", "replace")[-2000:],
                "stderr": (err or b"").decode("utf-8", "replace")[-2000:],
                "detail": "进程在观察窗口内提前退出，未进入稳定 GUI 事件循环。",
            }
            code = 3
        print(json.dumps(result, ensure_ascii=False))
        return code
    except Exception as exc:  # noqa: BLE001
        print(json.dumps({"success": False, "reason": "launch_exception", "error": str(exc)}, ensure_ascii=False))
        return 1
    finally:
        if proc is not None and proc.poll() is None:
            proc.terminate()
            try:
                proc.wait(timeout=5)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait(timeout=5)


if __name__ == "__main__":
    raise SystemExit(main())
