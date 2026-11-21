// Generates cases.json: the text layout cases measured in every engine (deterministic).
// Usage: node cases.js [out.json]
'use strict';
const fs = require('fs');

// Font families: the faces each has (missing faces are synthesized by the engines).
const FAMILIES = {
  // The fallback fonts SDM embeds (regular and bold only: the italic is synthesized).
  liberation: { name: 'Cmp Liberation', faces: { r: 'liberation-r', b: 'liberation-b' } },
  sans: { name: 'Cmp Sans', faces: { r: 'sans-r', b: 'sans-b', i: 'sans-i', bi: 'sans-bi' } },
  serif: { name: 'Cmp Serif', faces: { r: 'serif-r', b: 'serif-b', i: 'serif-i' } },
  mono: { name: 'Cmp Mono', faces: { r: 'mono-r', b: 'mono-b' } },
  carlito: { name: 'Cmp Carlito', faces: { r: 'carlito-r', b: 'carlito-b', i: 'carlito-i' } },
  caladea: { name: 'Cmp Caladea', faces: { r: 'caladea-r' } },
  dejavu: { name: 'Cmp DejaVu', faces: { r: 'dejavu-r' } },
  cjk: { name: 'Cmp CJK', faces: { r: 'cjk-r' } },
};

const SIZES = [9, 10, 11, 12, 13, 13.333, 14, 15, 16, 18, 20, 24, 32, 48];
const STYLES = [[false, false], [true, false], [false, true], [true, true]];

const WORDS = [
  'Hello', 'AV', 'To', 'WAVE', 'fi', 'office', 'affluent', 'flow', 'Typography', 'Yo', 'LT', 'P.', 'T,', 'Wa', 'ry',
  '1234567890', '3.14159', '$1,234.56', '(555) 010-9999', 'a+b=c', '50%', '#hashtag', '@user', 'e-mail', 'C:\\Path\\File.txt',
  'iiiiiiiiii', 'WWWWWWWWWW', 'mmmmm', '.,;:!?', '"quoted"', '\u201Csmart\u201D', 'it\u2019s', 'en\u2013dash', 'em\u2014dash',
  'ellipsis\u2026', 'caf\u00E9', 'na\u00EFve', '\u00C5ngstr\u00F6m', '\u00DCber', 'Stra\u00DFe', '\u20AC 9,99', 'x\u00B2',
];
const PHRASES = [
  'The quick brown fox jumps over the lazy dog',
  'Sphinx of black quartz, judge my vow.',
  'AVA WAVE To Ty Yo LT Wa P. T, F. VA',
  'office affluent flow fjord fifty',
  'Total: $1,234.56 (incl. 19% VAT)',
  'Hello, World!',
  'First Name',
  'OK',
  'Cancel',
  'Lorem ipsum dolor sit amet',
];
const PARAGRAPHS = [
  'The quick brown fox jumps over the lazy dog. Pack my box with five dozen liquor jugs.',
  'Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua.',
  'Wisej applications render forms in the browser; the server measures labels, buttons and grid cells to size them.',
  'AVAWAVE To Ty Yo office affluent fjord, (parentheses) and "quotes" - hyphen-ated words, slash/separated/paths and 50% numbers 1,234.56.',
  'Short words a b c d e f g h i j k l m n o p q r s t u v w x y z.',
  'Mixed: e-mail user@example.com visit https://example.com/path?query=1&b=2 now.',
];
const LONG_WORDS = [
  'Supercalifragilisticexpialidocious',
  'Donaudampfschifffahrtsgesellschaftskapit\u00E4n',
  'https://example.com/a/very/long/path/without/any/spaces/index.html',
  'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa',
];
const CJK = [
  '\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3092\u6E2C\u5B9A\u3057\u307E\u3059\u3002',
  '\u6F22\u5B57\u3068\u304B\u306A\u304C\u6DF7\u5728\u3059\u308B\u6587\u7AE0\u3067\u3059\u3002\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3092\u6E2C\u5B9A\u3057\u307E\u3059\u3002',
  '\u4E2D\u6587\u6587\u672C\u6D4B\u91CF\uFF0C\u5305\u62EC\u6807\u70B9\u7B26\u53F7\uFF01\u6771\u4EAC\u90FD\u6E0B\u8C37\u533A\uFF08\u65E5\u672C\uFF09',
];

// Deterministic pseudo-random choice.
let seed = 42;
function rnd() {
  seed = (seed * 1103515245 + 12345) & 0x7fffffff;
  return seed / 0x7fffffff;
}
function pick(list) {
  return list[Math.floor(rnd() * list.length)];
}

const cases = [];
function add(kind, c) {
  cases.push({
    id: `${kind}-${cases.length}`,
    kind,
    family: c.family,
    bold: !!c.bold,
    italic: !!c.italic,
    size: c.size,
    text: c.text,
    width: c.width ?? null,
    whiteSpace: c.whiteSpace ?? 'pre-wrap',
    overflowWrap: c.overflowWrap ?? 'normal',
    lineHeight: c.lineHeight ?? 'normal',
  });
}

const latin = Object.keys(FAMILIES).filter(f => f !== 'cjk');

// 1. Single lines: every family and style at every size, words and phrases.
for (const family of latin) {
  for (const [bold, italic] of STYLES) {
    for (const size of SIZES) {
      for (let k = 0; k < 3; k++) {
        const text = k === 0 ? pick(PHRASES) : pick(WORDS);
        add('single', { family, bold, italic, size, text, whiteSpace: 'pre' });
      }
    }
  }
}

// Kerning and ligature pairs at a few sizes.
for (const family of latin) {
  for (const text of ['AV', 'To', 'WAVE', 'fi', 'fl', 'ffi', 'Yo', 'LT', 'P.', 'office', 'AVAVAVAVAV', 'TeTeTe']) {
    for (const size of [12, 16, 32]) {
      add('kern', { family, size, text, whiteSpace: 'pre' });
    }
  }
}

// 2. Explicit line breaks.
const MULTI = [
  'First line\nSecond line',
  'One\nTwo\nThree\nFour',
  'Line with trailing spaces   \nnext',
  '\nleading empty line',
  'trailing empty line\n',
  'a\n\nb',
  'Name:\tValue',
  'CR LF\r\nbreak',
];
for (const family of latin) {
  for (const text of MULTI) {
    for (const size of [11, 13.333, 16, 24]) {
      const lineHeight = pick(['normal', 'normal', 1.2, '20px']);
      add('multiline', { family, bold: rnd() < 0.3, size, text, whiteSpace: pick(['pre-wrap', 'pre']), lineHeight });
    }
  }
}

// 3. Wrapping in a width.
const WIDTHS = [20, 37.5, 50, 64, 80, 100, 123.4, 150, 180, 200, 250, 300, 400];
for (const family of latin) {
  for (const text of PARAGRAPHS) {
    for (let k = 0; k < 8; k++) {
      const size = pick([11, 12, 13.333, 14, 16, 20]);
      add('wrap', {
        family, bold: rnd() < 0.3, italic: rnd() < 0.2, size, text,
        width: pick(WIDTHS), whiteSpace: pick(['normal', 'pre-wrap']),
        overflowWrap: pick(['normal', 'break-word', 'anywhere']), lineHeight: pick(['normal', 'normal', 1.2, '20px']),
      });
    }
  }
}

// 4. White space: leading, trailing and repeated spaces, normal vs pre-wrap.
const SPACES = ['  leading', 'trailing  ', 'multiple   spaces   inside', ' both ', 'a  b  c  d  e  f  g  h', 'tab\there'];
for (const family of ['liberation', 'sans', 'serif', 'mono', 'dejavu']) {
  for (const text of SPACES) {
    for (const whiteSpace of ['normal', 'pre-wrap', 'pre', 'nowrap']) {
      add('spaces', { family, size: pick([12, 13.333, 16]), text, whiteSpace });
      add('spaces', { family, size: pick([12, 13.333, 16]), text: text + ' ' + text, width: pick([40, 60, 90]), whiteSpace });
    }
  }
}

// 5. Long words: overflow-wrap normal, break-word and anywhere in narrow widths.
for (const family of latin) {
  for (const text of LONG_WORDS) {
    for (const overflowWrap of ['normal', 'break-word', 'anywhere']) {
      const size = pick([12, 13.333, 16]);
      add('longword', { family, size, text: 'A ' + text + ' word', width: pick([30, 50, 80, 120]), whiteSpace: 'normal', overflowWrap });
    }
  }
}

// 6. CJK.
for (const text of CJK) {
  for (const size of [12, 13.333, 16, 24]) {
    add('cjk', { family: 'cjk', size, text, whiteSpace: 'pre' });
    for (const width of [50, 100, 150]) {
      add('cjk', { family: 'cjk', size, text, width, whiteSpace: 'normal', lineHeight: pick(['normal', 1.2]) });
    }
  }
}

// 7. Line heights on wrapped text.
for (const family of latin) {
  for (const lineHeight of ['normal', 1, 1.2, 1.5, '20px', '17.5px']) {
    for (const size of [9, 13.333, 16, 22]) {
      add('lineheight', { family, size, text: PARAGRAPHS[0], width: 150, whiteSpace: 'normal', lineHeight });
    }
  }
}

const out = process.argv[2] || 'cases.json';
fs.writeFileSync(out, JSON.stringify({ families: FAMILIES, cases }, null, 0));
console.log(`${cases.length} cases -> ${out}`);
