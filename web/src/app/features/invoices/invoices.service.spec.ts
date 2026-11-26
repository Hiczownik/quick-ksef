import { DownloadFormat, fileNameFrom } from './invoices.service';

describe('fileNameFrom', () => {
  it.each([
    {
      header: "attachment; filename=FV_2026_11_001.pdf; filename*=UTF-8''FV_2026_11_001.pdf",
      name: 'FV_2026_11_001.pdf',
    },
    { header: 'attachment; filename="draft 1.pdf"', name: 'draft 1.pdf' },
    { header: 'attachment', name: 'invoice.pdf' },
    { header: null, name: 'invoice.pdf' },
  ])('reads "$name" from $header', ({ header, name }) => {
    expect(fileNameFrom(header, DownloadFormat.Pdf)).toBe(name);
  });
});
