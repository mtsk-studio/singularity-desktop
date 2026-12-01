#!/usr/bin/env node
'use strict';
const { createHash } = require('node:crypto');
const { createWriteStream } = require('node:fs');
const { mkdtemp, rm } = require('node:fs/promises');
const { tmpdir } = require('node:os');
const { join } = require('node:path');
const { Readable, Transform } = require('node:stream');
const { pipeline } = require('node:stream/promises');
const { spawn } = require('node:child_process');
const url = 'https://github.com/mtsk-studio/singularity-desktop/releases/download/v1.1.0/Singularity-Setup.exe';
const sha = 'CD7ED05F435AE544C7D53F950A09C6BB5800CAE2A79C24047093F1E770E642D9'.toLowerCase();
const size = 263995236;
async function main() {
  if (process.argv.includes('--help') || process.argv.includes('-h')) { console.log('npx singularity-desktop — download, verify and run the official Windows setup wizard.'); return; }
  if (process.argv.includes('--version')) { console.log('1.1.0'); return; }
  if (process.argv.length !== 2) throw Error('Unexpected argument. Use --help.');
  if (process.platform !== 'win32' || process.arch !== 'x64') throw Error('Requires Windows x64.');
  const temp = await mkdtemp(join(tmpdir(), 'singularity-npm-'));
  try {
    const path = join(temp, 'Singularity-Setup.exe');
    let target = new URL(url), response;
    const hosts = ['github.com', 'release-assets.githubusercontent.com', 'objects.githubusercontent.com'];
    for (let i=0; i<6; i++) {
      if (target.protocol !== 'https:' || target.username || target.password || target.port || !hosts.includes(target.hostname)) throw Error('Untrusted download redirect.');
      response = await fetch(target, { redirect: 'manual', signal: AbortSignal.timeout(1800000) });
      if ([301,302,303,307,308].includes(response.status)) { const next = response.headers.get('location'); await response.body?.cancel(); if (!next) throw Error('Missing redirect location.'); target = new URL(next,target); continue; }
      break;
    }
    if (!response?.ok || !response.body) throw Error('Download failed.');
    const hash = createHash('sha256'); let received = 0;
    console.log('Downloading and verifying official Singularity 1.1.0 installer...');
    await pipeline(Readable.fromWeb(response.body), new Transform({ transform(chunk,_,callback) {
      received += chunk.length; if (received>size) return callback(Error('Unexpected installer size.'));
      hash.update(chunk); callback(null,chunk);
    }}), createWriteStream(path,{flags:'wx'}));
    if (received!==size || hash.digest('hex')!==sha) throw Error('Installer integrity verification failed. No executable launched.');
    console.log('Verified. Starting official setup wizard; approve Windows prompts if requested.');
    await new Promise((resolve,reject)=>{const child=spawn(path,[],{stdio:'inherit',shell:false});child.once('error',reject);child.once('exit',code=>code===0?resolve():reject(Error('Setup exited with code '+code)));});
  } finally { await rm(temp,{recursive:true,force:true}); }
}
main().catch(error=>{console.error(error.message);process.exitCode=1;});
