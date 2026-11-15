#!/bin/sh
# Installs the limelight command for the user of this computer, thus each project can use it.
# The first argument is the folder that gets bin/limelight and share/limelight. The default is ~/.local.
set -e
cd "$(dirname "$0")/.."
prefix="${1:-$HOME/.local}"
app="$prefix/share/limelight"

rm -rf "$app"
# Only the libraries of this computer go into the folder, not the libraries of each platform.
dotnet publish src/Limelight.Cli -c Release -o "$app" --use-current-runtime --self-contained false --nologo -v quiet
mkdir -p "$prefix/bin"
printf '#!/bin/sh\nexec "%s/Limelight.Cli" "$@"\n' "$app" > "$prefix/bin/limelight"
chmod +x "$prefix/bin/limelight"

echo "Installed $prefix/bin/limelight."
case ":$PATH:" in
  *":$prefix/bin:"*) ;;
  *) echo "Add $prefix/bin to your PATH." ;;
esac
echo
echo "To give Limelight to Claude Code in each project of this user:"
echo "  claude mcp add --scope user limelight -- $prefix/bin/limelight mcp"
echo "To tell an LLM in a different project about Limelight, put this text into its CLAUDE.md or AGENTS.md:"
"$prefix/bin/limelight" agents
