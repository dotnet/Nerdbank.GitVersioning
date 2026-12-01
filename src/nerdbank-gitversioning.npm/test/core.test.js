'use strict';
const assert = require('node:assert/strict');
const { test } = require('node:test');
const fs = require('fs');
const path = require('path');
const childProcess = require('child_process');
const { getNbgvCommand } = require('../out/core');

function toolPath(framework) {
    return path.resolve(__dirname, '../out/nbgv.cli/tools', framework, 'any/nbgv.dll');
}

for (const major of [10, 11]) {
    test(`selects the bundled tool matching the installed .NET ${major} runtime`, context => {
        context.mock.method(fs, 'existsSync', file => [10, 11].some(version => file === toolPath(`net${version}.0`)));
        context.mock.method(childProcess, 'execSync', () => `Microsoft.NETCore.App ${major}.0.0 [/dotnet/shared/Microsoft.NETCore.App]`);

        assert.equal(getNbgvCommand(), `dotnet "${toolPath(`net${major}.0`)}"`);
    });
}

test('prefers .NET 11 when both supported runtimes are installed', context => {
    context.mock.method(fs, 'existsSync', file => [10, 11].some(version => file === toolPath(`net${version}.0`)));
    context.mock.method(childProcess, 'execSync', () => 'Microsoft.NETCore.App 10.0.0 [/dotnet/shared/Microsoft.NETCore.App]\nMicrosoft.NETCore.App 11.0.0 [/dotnet/shared/Microsoft.NETCore.App]');

    assert.equal(getNbgvCommand(), `dotnet "${toolPath('net11.0')}"`);
});

test('does not select legacy .NET 8 or 9 payloads', context => {
    context.mock.method(fs, 'existsSync', file => [8, 9].some(version => file === toolPath(`net${version}.0`)));
    context.mock.method(childProcess, 'execSync', () => 'Microsoft.NETCore.App 8.0.0 [/dotnet/shared/Microsoft.NETCore.App]\nMicrosoft.NETCore.App 9.0.0 [/dotnet/shared/Microsoft.NETCore.App]');

    assert.throws(() => getNbgvCommand(), /Could not find nbgv tool/);
});
