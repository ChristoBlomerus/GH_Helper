// @vitest-environment node
import { describe, expect, test } from 'vitest'
import { runProcess } from './modProcess'

// Real child processes: the current Node, told what to print and how to end.
const node = (script: string): [string, string[]] => [process.execPath, ['-e', script]]

describe('runProcess', () => {
  test('gives what the program printed, and exit code 0', async () => {
    const [command, args] = node('console.log("hello")')

    expect(await runProcess(command, args)).toEqual({ exitCode: 0, stdout: 'hello\n' })
  })

  test('a program that ends with an error code is a result, not a failure, with its output kept', async () => {
    const [command, args] = node(
      'console.log("{\\"outcome\\":\\"GameRunning\\"}"); process.exit(4)'
    )

    expect(await runProcess(command, args)).toEqual({
      exitCode: 4,
      stdout: '{"outcome":"GameRunning"}\n'
    })
  })

  test('rejects when the program cannot be started', async () => {
    await expect(runProcess('C:\\no\\such\\program.exe', [])).rejects.toThrow()
  })

  test('rejects, and stops the program, when it takes longer than the time allowed', async () => {
    const [command, args] = node('setInterval(() => {}, 1000)')

    await expect(runProcess(command, args, 300)).rejects.toThrow()
  })
})
