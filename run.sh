#!/bin/sh
# run.sh <set>: swap the cameras of one set
dotnet build src/Cli -c Release -v q --nologo 2>&1 | grep -E "error" | sort -u | head
dotnet src/Cli/bin/Release/net9.0/walkin.dll corpus/$1 out/$1
