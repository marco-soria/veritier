// @vitest-environment node
import { build, type Rolldown } from 'vite';
import { beforeAll, describe, expect, it, vi } from 'vitest';

describe('the production bundle', () => {
  let files: { name: string; text: string }[];

  beforeAll(async () => {
    // Vitest sets it to "test", which would build the development bundle.
    vi.stubEnv('NODE_ENV', 'production');
    const result = (await build({ logLevel: 'error', build: { write: false } })) as Rolldown.RolldownOutput;
    vi.unstubAllEnvs();
    files = result.output.map((file) => ({
      name: file.fileName,
      text: file.type === 'chunk' ? file.code : Buffer.from(file.source).toString('utf8'),
    }));
  }, 60_000);

  it('has both pages', () => {
    expect(files.map((file) => file.name)).toEqual(expect.arrayContaining(['index.html', 'redirect.html']));
  });

  it('has no development sign-in', () => {
    for (const { name, text } of files) {
      expect(text, name).not.toContain('/dev/token');
      expect(text, name).not.toContain('analyst2');
      expect(text, name).not.toContain('Development sign-in');
    }
  });

  it('has no source map', () => {
    expect(files.filter(({ name, text }) => name.endsWith('.map') || text.includes('sourceMappingURL'))).toEqual([]);
  });

  it('has no inline script, style or event handler', () => {
    for (const { name, text } of files.filter((file) => file.name.endsWith('.html'))) {
      expect(text, name).not.toMatch(/<script(?![^>]*\ssrc=)/i);
      expect(text, name).not.toMatch(/<style|\sstyle=|\son[a-z]+=/i);
    }
  });

  it('applies the theme before the first paint on both pages', () => {
    for (const { name, text } of files.filter((file) => file.name.endsWith('.html'))) {
      expect(text, name).toMatch(/<script src="\/theme\.js"><\/script>[^]*<link rel="stylesheet"/);
    }
  });

  it('has no data: address, which the CSP refuses', () => {
    for (const { name, text } of files.filter((file) => /\.(?:html|css)$/.test(file.name))) {
      expect(text, name).not.toMatch(/data:[a-z]+\//i);
    }
  });
});
