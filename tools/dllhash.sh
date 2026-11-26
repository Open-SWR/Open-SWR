#!/bin/sh
# Prints md5 of every project DLL from a deterministic Release build without debug info.
# Usage: sh dllhash.sh [repo dir]   (default: current dir)
cd "${1:-.}" || exit 1
LOG=$(mktemp)
dotnet build OpenSWR.sln -c Release -p:Deterministic=true -p:DebugType=none -p:IncludeSourceRevisionInInformationalVersion=false "-p:PathMap=$(pwd -W 2>/dev/null || pwd)=X" --no-incremental -nologo -v q >"$LOG" 2>&1 || { tail -30 "$LOG"; echo BUILD FAILED; exit 1; }
dotnet build godot/OpenSWR.csproj -c Release -p:Deterministic=true -p:DebugType=none -p:IncludeSourceRevisionInInformationalVersion=false "-p:PathMap=$(pwd -W 2>/dev/null || pwd)=X" --no-incremental -nologo -v q >>"$LOG" 2>&1 || { echo GODOT BUILD FAILED; exit 1; }
for f in src/OpenSWR.Data/bin/Release/net8.0/OpenSWR.Data.dll src/OpenSWR.Sim/bin/Release/net8.0/OpenSWR.Sim.dll tests/OpenSWR.Tests/bin/Release/net10.0/OpenSWR.Tests.dll tools/aimatch/bin/Release/net10.0/aimatch.dll tools/drawdiff/bin/Release/net10.0/drawdiff.dll $(ls godot/.godot/mono/temp/bin/Release/OpenSWR.dll 2>/dev/null); do md5sum "$f"; done
