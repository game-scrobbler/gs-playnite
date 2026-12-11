import assert from 'node:assert/strict';
import { test } from 'node:test';

import { commandHeads, shellInput, shellReadsStdin } from './shell-input.mjs';

const input = (...words) => shellInput(words, words[0]);

test('a noexec POSIX shell neither runs its -c script nor its stdin', () => {
  for (const words of [
    ['bash', '-n', '-c', 'git push origin main'],
    ['bash', '-nc', 'git push origin main'],
    ['sh', '-o', 'noexec', '-c', 'git push origin main'],
    ['bash', '-n'],
  ])
    assert.deepEqual(input(...words), {
      script: null,
      stdin: false,
      chdirs: [],
      noexec: true,
    });
  assert.equal(input('bash', '-n', '+n', '-c', 'x').script, 'x');
  assert.equal(input('bash', '-n', '-i', '-c', 'x').script, 'x');
  assert.equal(input('bash', '-o', 'pipefail', '-c', 'x').script, 'x');
});

test('zsh -o exec, the inverse of noexec, runs the script again', () => {
  for (const words of [
    ['zsh', '-n', '-o', 'exec', '-c', 'x'],
    ['zsh', '-n', '-o', 'EXEC', '-c', 'x'],
    ['zsh', '-o', 'no_exec', '+o', 'noexec', '-c', 'x'],
    ['zsh', '-o', 'NO_EXEC', '-o', 'exec', '-c', 'x'],
  ])
    assert.equal(input(...words).script, 'x', words.join(' '));
  for (const words of [
    ['zsh', '+o', 'exec', '-c', 'x'],
    ['zsh', '-o', 'No_Exec', '-c', 'x'],
  ])
    assert.equal(input(...words).script, null, words.join(' '));
});

test('pwsh -CommandWithArgs takes the next operand as source, later ones as $args literals', () => {
  for (const flag of ['-CommandWithArgs', '-cwa', '--cwa'])
    assert.equal(
      input('pwsh', flag, 'Write-Output $args', 'a; git push').script,
      "Write-Output 'a; git push'"
    );
  assert.equal(
    input('pwsh', '-Command', 'Write-Output', 'a').script,
    'Write-Output a'
  );
  assert.equal(input('pwsh', '-cwa', '-').stdin, true);
});

test('operands after an inline script replace the parameters that read them', () => {
  assert.equal(
    input('pwsh', '-cwa', 'gh @args', 'pr', "it's").script,
    "gh 'pr' 'it''s'"
  );
  assert.equal(
    input('sh', '-c', 'gh "$@" $1 ${0}', 'zero', 'pr', "it's").script,
    // "$@" keeps its double quotes; unquoted parameters are single-quoted.
    `gh "pr" "it's" 'pr' 'zero'`
  );
  // No operands at all: "$@" is no word, $1 is empty, $0 stays the shell's.
  assert.equal(input('sh', '-c', 'gh "$@"').script, 'gh ');
  assert.equal(input('sh', '-c', 'echo $0 "$1"').script, 'echo $0 ""');
});

test('operands bound into quotes cannot change the surrounding script', () => {
  // A double quote passed as $1 stays inside the single-quoted echo.
  assert.equal(
    input('sh', '-c', "echo '$1'; gh pr view 1", '_', '"').script,
    "echo '$1'; gh pr view 1"
  );
  assert.equal(
    input('sh', '-c', 'echo "$1"', '_', '"$(x)').script,
    'echo "\\"\\$(x)"'
  );
  assert.equal(
    input('pwsh', '-cwa', 'gh $args[-1]', 'a', 'b').script,
    "gh 'b'"
  );
});

test('only zsh attaches a value to -o; bash -oc reads -o then -c', () => {
  assert.equal(input('bash', '-oc', 'pipefail', 'x').script, 'x');
  assert.equal(input('zsh', '-onoexec', '-c', 'x').noexec, true);
  // The long form turns execution back on; +- turns it off.
  assert.equal(input('zsh', '-n', '--exec', '-c', 'x').script, 'x');
  assert.equal(input('zsh', '+-exec', '-c', 'x').noexec, true);
});

test('round 5: binding follows the shell exactly or not at all', () => {
  // A word that is exactly "$@" disappears with no operands.
  assert.equal(input('sh', '-c', 'gh "$@" x', '_').script, 'gh  x');
  assert.equal(input('sh', '-c', 'gh "x$@"', '_').script, 'gh "x"');
  assert.equal(input('sh', '-c', 'gh "$@"', '_', '').script, 'gh ""');
  // Inside an expandable string @args is text and a subscript stays text.
  assert.equal(
    input('pwsh', '-cwa', 'Write-Output "@args"', 'sample').script,
    'Write-Output "@args"'
  );
  assert.equal(
    input('pwsh', '-cwa', 'Write-Output "$args[1]"', 'alpha', 'beta').script,
    'Write-Output "alpha beta[1]"'
  );
  // A function body or substitution has its own parameters: left unbound.
  assert.equal(
    input('sh', '-c', 'f() { gh $1; }; f view', '_', 'merge').script,
    'f() { gh $1; }; f view'
  );
  assert.equal(
    input('pwsh', '-cwa', '& { gh @args } view', 'merge').script,
    '& { gh @args } view'
  );
  // zsh honors startup -n even when interactive; bash ignores it.
  assert.equal(input('zsh', '-i', '-n', '-c', 'x').noexec, true);
  assert.equal(input('bash', '-i', '-n', '-c', 'x').script, 'x');
});

test('round 5: only a shell that can run stdin receives a heredoc', () => {
  const reads = (...words) => shellReadsStdin(words, words[0]);
  assert.equal(reads('bash'), true);
  assert.equal(reads('bash', '-s'), true);
  assert.equal(reads('bash', '-c', ':'), false);
  assert.equal(reads('bash', '-c', 'sh'), true);
  assert.equal(reads('bash', '-n'), false);
});

test('round 6: binding gives up when the shell would not use these operands', () => {
  for (const script of [
    'set -- main; git push origin "$1"',
    'shift; git push origin "$1"',
    'eval "$1"',
    '. ./env; echo $1',
    'f() { echo $1; }; f',
  ])
    assert.equal(input('sh', '-c', script, '_', 'x').script, script, script);
  // A word "function" that is only printed does not count.
  assert.equal(
    input('sh', '-c', 'echo function; gh "$@"', '_', 'pr').script,
    'echo function; gh "pr"'
  );
  // Fields split as the shell splits them; a glob value is left unbound.
  assert.equal(
    input('bash', '-c', 'printf "<%s>" pre$1/post', '_', ' a ').script,
    `printf "<%s>" pre 'a' /post`
  );
  assert.equal(input('sh', '-c', 'echo $1', '_', '*').script, 'echo $1');
  // A binding past the budget is left unbound.
  const big = 'x'.repeat(16 * 1024);
  const many = Array(64).fill('$1').join(' ');
  assert.equal(
    input('sh', '-c', `echo ${many}`, '_', big).script,
    `echo ${many}`
  );
});

test('round 6: disabled binding returns the original script', () => {
  assert.equal(
    shellInput(['sh', '-c', 'echo "$1"', '_', 'sample'], 'sh', false).script,
    'echo "$1"'
  );
  assert.equal(
    shellInput(['pwsh', '-cwa', 'Write-Output $args', 'sample'], 'pwsh', false)
      .script,
    'Write-Output $args'
  );
});

test('round 6: PowerShell quotes, script blocks and rebinding are honored', () => {
  assert.equal(
    input('pwsh', '-cwa', 'Write-Output ‘$args’', 'sample').script,
    'Write-Output ‘$args’'
  );
  assert.equal(
    input('pwsh', '-cwa', 'Write-Output $args[0]', 'it’s').script,
    "Write-Output 'it’’s'"
  );
  assert.equal(
    input('pwsh', '-cwa', "Write-Output '{x}'; gh @args", 'pr').script,
    "Write-Output '{x}'; gh 'pr'"
  );
  assert.equal(
    input('pwsh', '-cwa', '$args = 1; gh $args', 'pr').script,
    '$args = 1; gh $args'
  );
});

test('round 6: command names are read in command position, quotes removed', () => {
  assert.deepEqual(commandHeads(`b"a"s"h" -c x`).heads, ['bash']);
  assert.deepEqual(commandHeads('echo cat; X=1 sed s/a/b/ <in').heads, [
    'echo',
    'sed',
  ]);
  assert.equal(commandHeads('echo $(cat)').unknown, true);
  assert.equal(commandHeads('f() { :; }').functions, true);
});
