/** Hands a file to the browser's download, as if the user clicked a link to it. */
export function saveFile(content: Blob, fileName: string, doc: Document = document): void {
  const url = URL.createObjectURL(content);
  const link = doc.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  // The object URL keeps the file in memory until it's released.
  URL.revokeObjectURL(url);
}
