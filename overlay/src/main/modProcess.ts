import { execFile } from 'node:child_process'
import type { ProcessResult } from './modTool'

/** Installing copies BepInEx (a few MB), which takes seconds; a minute and a half is long past anything normal. */
export const MOD_PROCESS_TIMEOUT_MS = 90_000
/** The host prints one JSON line; a runaway program must not fill the memory. */
const MAX_OUTPUT_BYTES = 1024 * 1024

/**
 * Runs a program with no window and waits for it. A program that ends with a non-zero exit code is a normal result (the host's
 * `mod` command uses exit codes for "game running" and the like); one that cannot be started, or is killed after the timeout,
 * rejects.
 */
export function runProcess(
  command: string,
  args: string[],
  timeoutMs: number = MOD_PROCESS_TIMEOUT_MS
): Promise<ProcessResult> {
  return new Promise((resolve, reject) => {
    execFile(
      command,
      args,
      { windowsHide: true, timeout: timeoutMs, maxBuffer: MAX_OUTPUT_BYTES, encoding: 'utf8' },
      (error, stdout) => {
        if (error === null) {
          resolve({ exitCode: 0, stdout })
          return
        }
        const exitCode = (error as { code?: unknown }).code
        // A number is the program's own exit code; anything else (ENOENT, a timeout kill, too much output) is a failure to run it.
        if (typeof exitCode === 'number' && !(error as { killed?: boolean }).killed) {
          resolve({ exitCode, stdout })
        } else {
          reject(error)
        }
      }
    )
  })
}
