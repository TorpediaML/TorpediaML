#!/bin/sh
# Starts the game with TorpediaML on Linux. Arguments are passed on to the game.
# In braces so the shell reads the whole script before an update replaces it.
{
dir=$(dirname "$(readlink -f "$0")")

# The loader starts this script this way to restart the game after staging an update.
if [ "$1" = --after-exit ]; then
    while kill -0 "$2" 2>/dev/null; do sleep 0.2; done
    shift 2
fi

# Applies the update the loader staged, or removes an incomplete one.
stage="$dir/TorpediaML/update"
if [ -f "$stage/ready" ]; then
    cp -R "$stage/TorpediaML" "$stage/TorpediaML.sh" "$dir/" && rm -rf "$stage" && exec "$dir/TorpediaML.sh" "$@"
    echo "TorpediaML: the update in $stage could not be applied" >&2
elif [ -d "$stage" ]; then
    rm -rf "$stage"
fi

# The game is next to this script, else in the Torpedia folder beside this script's folder.
if [ -f "$dir/torpedia" ]; then
    game=$dir
else
    game=$dir/../Torpedia
fi
if [ ! -f "$game/torpedia" ]; then
    echo "TorpediaML: torpedia was not found in $game. Put the folder that holds TorpediaML.sh next to the Torpedia game folder." >&2
    exit 1
fi

cd "$game" || exit 1
# The same exclude list as in TorpediaML.exe: the game's own assemblies are compiled at run time.
DOTNET_STARTUP_HOOKS="$dir/TorpediaML/TorpediaML.Loader.dll" \
DOTNET_ReadyToRunExcludeList="Brutal.Box2D;Brutal.Buffers;Brutal.Collections;Brutal.Core;Brutal.Glfw;Brutal.Gli;Brutal.ImGui.Abstractions;Brutal.ImGui.Backends;Brutal.ImGui;Brutal.ImGui.Extensions;Brutal.ImPlot;Brutal.Interop;Brutal.Ktx;Brutal.Localization;Brutal.Logging;Brutal.Maths;Brutal.Memory;Brutal.Miniaudio;Brutal.Monitor.Common;Brutal.Monitor.Host;Brutal.Numerics;Brutal.OpenGl;Brutal.ShaderC;Brutal.Stb;Brutal.Strings;Brutal.Texture.Abstractions;Brutal.Texture;Brutal.Vulkan.Abstractions;Brutal.Vulkan;Torpedia;Torpedia.Profiling" \
    exec ./torpedia "$@"
}
