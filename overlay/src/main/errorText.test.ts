// @vitest-environment node
import { describe, expect, it } from 'vitest'
import { errorForLog, errorSummary, redactHome } from './errorText'

const HOME = 'C:\\Users\\someone'

describe('redactHome', () => {
  it('replaces the home folder with %USERPROFILE%', () => {
    expect(redactHome("ENOENT: open 'C:\\Users\\someone\\AppData\\x.json'", HOME)).toBe(
      "ENOENT: open '%USERPROFILE%\\AppData\\x.json'"
    )
  })

  it('ignores letter case and also catches the forward-slash spelling', () => {
    expect(redactHome('c:\\users\\SOMEONE\\a and C:/Users/someone/b', HOME)).toBe(
      '%USERPROFILE%\\a and %USERPROFILE%/b'
    )
  })

  it('replaces every occurrence', () => {
    expect(redactHome(`${HOME} ${HOME}`, HOME)).toBe('%USERPROFILE% %USERPROFILE%')
  })

  it('leaves text without the home folder alone, and an empty home does nothing', () => {
    expect(redactHome('D:\\games\\x', HOME)).toBe('D:\\games\\x')
    expect(redactHome('abc', '')).toBe('abc')
  })

  it('does not treat regular-expression characters in the home folder as patterns', () => {
    expect(redactHome('C:\\Users\\a+b\\f and C:\\Users\\aab\\f', 'C:\\Users\\a+b')).toBe(
      '%USERPROFILE%\\f and C:\\Users\\aab\\f'
    )
  })
})

describe('errorSummary', () => {
  it('gives the error code when there is one, without any path', () => {
    const error = Object.assign(new Error("EACCES: permission denied, open 'C:\\Users\\x\\y'"), {
      code: 'EACCES'
    })

    expect(errorSummary(error)).toBe('EACCES')
  })

  it('gives the error name when there is no code, and a fixed word for anything else', () => {
    expect(errorSummary(new TypeError('boom'))).toBe('TypeError')
    expect(errorSummary('text')).toBe('unknown error')
    expect(errorSummary(null)).toBe('unknown error')
  })
})

describe('errorForLog', () => {
  it('is the full error text with the home folder redacted', () => {
    expect(errorForLog(new Error(`cannot read ${HOME}\\settings.json`), HOME)).toBe(
      'Error: cannot read %USERPROFILE%\\settings.json'
    )
  })
})
