// Exact scanner identity and modern C# regression canaries; no scanner execution here.
import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';

export const VERSION = '1.189.0';
export const IMAGE = 'semgrep/semgrep@sha256:5884bd496a9a72a5f30c6660970c19ee1925b2ef9df24b677ca579e8e2de6b8f';
export const RULE_COMMIT = '40b8c63f75dc7c22c8a77482d73bfb864b146f7e';
const RULE = 'crecisol-c07-csharp-process-launch';
const EXPECTED_LINES = [7, 9];

export function modernCsharpFixtures(marker) {
  if (typeof marker !== 'string' || !/^[A-Za-z0-9_]+$/.test(marker)) throw Error('C07-06 SAST NO-GO: invalid fixture marker');
  return {
    'b.cs': [
      '// ' + marker,
      'class Fixture(int value) {',
      '  string Label { get; set; } = """fixture""";',
      '  void Check(Fixture? other) {',
      '    other?.Label = "changed";',
      '#if FIXTURE',
      '    System.Diagnostics.Process.Start("fixture-one");',
      '#else',
      '    System.Diagnostics.Process.Start("fixture-two");',
      '#endif',
      '  }',
      '}'
    ].join('\n') + '\n',
    'clean-modern.cs': [
      'class CleanFixture(int value) {',
      '  string Label { get; set; } = """fixture""";',
      '  void Check(CleanFixture? other) { other?.Label = "safe"; }',
      '  int Value => value;',
      '}'
    ].join('\n') + '\n'
  };
}

export function requireModernCsharpProof(proof) {
  if (proof?.complete !== true || !Array.isArray(proof.findings)) throw Error('C07-06 SAST NO-GO: incomplete modern C# fixture');
  const observed = proof.findings.filter(f => f.path === 'b.cs' && f.rule === RULE).map(f => f.line).sort((a,b) => a-b);
  if (observed.length !== EXPECTED_LINES.length || !observed.every((n,i) => n === EXPECTED_LINES[i])) throw Error('C07-06 SAST NO-GO: modern C# preprocessor branch coverage incomplete');
  if (proof.findings.some(f => f.path === 'clean-modern.cs')) throw Error('C07-06 SAST NO-GO: clean modern C# fixture flagged');
}

export function selfTest() {
  const fixtures = modernCsharpFixtures('FIXTURE_MARKER');
  const lines = fixtures['b.cs'].split('\n');
  const good = {complete:true,findings:EXPECTED_LINES.map(line => ({path:'b.cs',rule:RULE,line}))};
  let n = 0;
  const test = fn => { fn(); n++; };
  test(() => assert.deepEqual(Object.keys(fixtures), ['b.cs','clean-modern.cs']));
  test(() => assert.ok(EXPECTED_LINES.every(line => lines[line-1].includes('System.Diagnostics.Process.Start'))));
  test(() => assert.throws(() => modernCsharpFixtures('bad\nmarker')));
  test(() => assert.doesNotThrow(() => requireModernCsharpProof(good)));
  test(() => assert.throws(() => requireModernCsharpProof({...good,complete:false})));
  test(() => assert.throws(() => requireModernCsharpProof({...good,findings:good.findings.slice(0,1)})));
  test(() => assert.throws(() => requireModernCsharpProof({...good,findings:[...good.findings,good.findings[0]]})));
  test(() => assert.throws(() => requireModernCsharpProof({...good,findings:[...good.findings,{path:'clean-modern.cs',rule:RULE,line:3}]})));
  test(() => assert.throws(() => requireModernCsharpProof({...good,findings:good.findings.map(f=>({...f,line:f.line+1}))})));
  test(() => assert.throws(() => requireModernCsharpProof({...good,findings:good.findings.map(f=>({...f,rule:'other'}))})));
  return n;
}
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) console.log('PASS C07-06 modern C# oracle: '+selfTest()+' controls (synthetic reports; real parser required)');
