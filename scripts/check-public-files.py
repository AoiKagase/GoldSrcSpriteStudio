"""Check that local AI workspace files cannot enter the public source tree."""

from pathlib import Path
import subprocess
import sys


PRIVATE_PROBES = (
    "AGENTS.md", "src/AGENTS.md", "AGENTS.override.md", "CLAUDE.md",
    "CLAUDE.local.md", "GEMINI.md", "CODEX_START.md", "PRODUCT.md", "DESIGN.md",
    ".agents/settings.json", ".codex/config.toml", ".claude/settings.json",
    ".gemini/settings.json", ".cursor/rules/local.mdc", ".cursorrules",
    ".cursorignore", ".aider.conf.yml", ".planning/STATE.md",
    ".superpowers/notes.md", "docs/superpowers/plans/example.md",
    ".github/copilot-instructions.md", ".github/instructions/example.instructions.md",
    ".github/prompts/example.prompt.md", ".github/agents/example.agent.md",
)
PUBLIC_PROBES = (
    "README.md", "docs/01-requirements.md",
    "src/SpriteStudio.Core/SpriteDocument.cs", ".github/workflows/ci.yml",
)


def git(*args: str, input_text: str | None = None) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        ["git", *args], cwd=Path(__file__).resolve().parent.parent,
        input=input_text, text=True, capture_output=True, check=False,
    )


def main() -> int:
    probes = (*PRIVATE_PROBES, *PUBLIC_PROBES)
    ignored = git("check-ignore", "--no-index", "-z", "--stdin", input_text="\0".join(probes) + "\0")
    if ignored.returncode not in (0, 1):
        print("FAIL: could not check Git ignore rules.", file=sys.stderr)
        return 1
    matches = set(ignored.stdout.split("\0"))
    if not set(PRIVATE_PROBES).issubset(matches) or set(PUBLIC_PROBES) & matches:
        print("FAIL: private/public ignore rule regression.", file=sys.stderr)
        return 1

    tracked = git("ls-files", "-z")
    if tracked.returncode != 0:
        print("FAIL: could not inspect tracked files.", file=sys.stderr)
        return 1
    paths = [p for p in tracked.stdout.split("\0") if p]
    # Use Git's own matching rules so nested instructions are covered too.
    tracked_ignored = git(
        "check-ignore", "--no-index", "-z", "--stdin",
        input_text="\0".join(paths) + "\0",
    )
    if tracked_ignored.returncode not in (0, 1):
        print("FAIL: could not inspect tracked ignore matches.", file=sys.stderr)
        return 1
    if tracked_ignored.stdout:
        print("FAIL: ignored local files are still tracked; untrack them before publishing.", file=sys.stderr)
        return 1
    print(f"PASS: {len(PRIVATE_PROBES)} private and {len(PUBLIC_PROBES)} public probes; no ignored files tracked.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
