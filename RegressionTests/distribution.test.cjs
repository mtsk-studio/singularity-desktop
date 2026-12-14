const test = require('node:test');
const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {join} = require('node:path');
const vm = require('node:vm');
const {Writable} = require('node:stream');
const {EventEmitter} = require('node:events');
const {createHash} = require('node:crypto');

const source = readFileSync(join(__dirname, '../Distribution/npm/install.cjs'), 'utf8');
const metadata = require('../Distribution/npm/package.json');
const bytes = Buffer.from('fixture');
const digest = createHash('sha256').update(bytes).digest('hex');

// Run the actual CLI logic against a tiny memory-only payload. No installer is started.
async function run(responses, args = [], platform = 'win32') {
    const calls = {requests: [], launched: 0, cleaned: 0, messages: []};
    const fake = {
        'node:fs/promises': {
            mkdtemp: async () => 'fixture',
            rm: async () => { calls.cleaned++; }
        },
        'node:fs': {
            createWriteStream: () => new Writable({write(chunk, encoding, done) {done();}})
        },
        'node:child_process': {
            spawn(file, args, options) {
                assert.equal(options.shell, false);
                assert.equal(args.length, 0);
                calls.launched++;
                const child = new EventEmitter();
                queueMicrotask(() => child.emit('exit', 0));
                return child;
            }
        }
    };
    const script = source.replace(/const size = \d+;/, 'const size = ' + bytes.length + ';')
        .replace(/const sha = '[\dA-F]+'/i, "const sha = '" + digest + "'");
    const process = {argv: ['node','install.cjs',...args], platform, arch: 'x64'};
    await vm.runInNewContext(script, {
        URL, AbortSignal, process,
        console: {log: m => calls.messages.push(m), error: m => calls.messages.push(m)},
        require: name => fake[name] || require(name),
        fetch: async (target, options) => {
            assert.equal(options.redirect, 'manual');
            calls.requests.push(target.hostname);
            return responses.shift();
        }
    });
    return {...calls, error: process.exitCode};
}

test('npm metadata and version agree without downloading', async () => {
    const result = await run([], ['--version']);
    assert.deepEqual(result.messages, [metadata.version]);
    assert.equal(result.requests.length, 0);
});

test('unsupported platform exits before touching the network', async () => {
    const result = await run([], [], 'linux');
    assert.equal(result.error, 1);
    assert.equal(result.requests.length, 0);
});

test('trusted redirect and matching bytes launch once then clean up', async () => {
    const result = await run([Response.redirect('https://release-assets.githubusercontent.com/file'), new Response(bytes)]);
    assert.equal(result.error, undefined);
    assert.equal(result.launched, 1);
    assert.equal(result.cleaned, 1);
});

test('external redirect is rejected before a second request', async () => {
    const result = await run([Response.redirect('https://example.org/file')]);
    assert.equal(result.error, 1);
    assert.equal(result.requests.length, 1);
    assert.equal(result.launched, 0);
    assert.equal(result.cleaned, 1);
});

for (const payload of ['a','wrong!!','too long']) {
    test('invalid installer payload of length ' + payload.length + ' cannot launch', async () => {
        const result = await run([new Response(payload)]);
        assert.equal(result.error, 1);
        assert.equal(result.launched, 0);
        assert.equal(result.cleaned, 1);
    });
}
