/** `20261119T175000Z`: sorts by time and is a legal file name; used to name a damaged file that is moved aside. */
export function fileStamp(date: Date): string {
  return date.toISOString().replace(/[-:]/g, '').replace(/\.\d+/, '')
}
