#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
mkdir -p build
swiftc -j 1 -O -parse-as-library -module-cache-path build/modules \
    -o build/test_agents mac/agents.swift tools/test_agents.swift
fixtures=$(mktemp -d "$PWD/build/synthetic.XXXXXXXX")
build/test_agents "$fixtures"
