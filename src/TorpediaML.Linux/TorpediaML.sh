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

DOTNET_STARTUP_HOOKS="$dir/TorpediaML/TorpediaML.Loader.dll" DOTNET_ReadyToRun=0 exec "$dir/torpedia" "$@"
}
