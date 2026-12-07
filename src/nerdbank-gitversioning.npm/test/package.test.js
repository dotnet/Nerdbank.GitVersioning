'use strict';
const assert = require('node:assert/strict');
const { test } = require('node:test');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { execSync } = require('child_process');

test('packages only supported runtimes even when legacy build outputs remain', context => {
    const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'nbgv-npm-'));
    context.after(() => fs.rmSync(directory, { recursive: true, force: true }));
    fs.copyFileSync(path.join(__dirname, '../package.json'), path.join(directory, 'package.json'));
    fs.writeFileSync(path.join(directory, 'index.js'), '');
    fs.writeFileSync(path.join(directory, 'index.d.ts'), '');

    for (const major of [8, 9, 10, 11]) {
        const frameworkDirectory = path.join(directory, 'nbgv.cli/tools', `net${major}.0`, 'any');
        fs.mkdirSync(frameworkDirectory, { recursive: true });
        fs.writeFileSync(path.join(frameworkDirectory, 'nbgv.dll'), '');
    }

    const [result] = JSON.parse(execSync('npm pack --dry-run --json --ignore-scripts --offline', {
        cwd: directory,
        encoding: 'utf8',
    }));
    const files = result.files.map(file => file.path);
    const frameworks = files
        .map(file => /^nbgv\.cli\/tools\/([^/]+)\/any\/nbgv\.dll$/.exec(file)?.[1])
        .filter(Boolean)
        .sort();

    assert.deepEqual(frameworks, ['net10.0', 'net11.0']);
    assert.ok(files.includes('index.js'));
    assert.ok(files.includes('index.d.ts'));
});
