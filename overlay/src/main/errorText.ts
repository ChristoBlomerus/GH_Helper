/** Replaces the user's home folder in text (either slash spelling, any letter case) so logs and dialogs don't carry the Windows user name. */
export function redactHome(text: string, home: string): string {
  if (home.length === 0) return text
  const pattern = home
    .split(/[\\/]+/)
    .map((part) => part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'))
    .join('[\\\\/]+')
  return text.replace(new RegExp(pattern, 'gi'), '%USERPROFILE%')
}

/** A short, path-free description of an error for a dialog: its code (`EACCES`), else its name. */
export function errorSummary(error: unknown): string {
  if (!(error instanceof Error)) return 'unknown error'
  const code = (error as NodeJS.ErrnoException).code
  return typeof code === 'string' && code.length > 0 ? code : error.name
}

/** The full error text for the log file, with the home folder redacted. */
export function errorForLog(error: unknown, home: string): string {
  return redactHome(String(error), home)
}
