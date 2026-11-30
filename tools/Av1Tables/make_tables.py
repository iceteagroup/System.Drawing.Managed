#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC.
"""Generates the constant tables of the AV1 decoder (NET/System/Drawing/Engine/Codecs/Av1/Av1Tables.g.cs and
Av1QuantizerMatrix.bin) from the AV1 specification sources (https://github.com/AOMediaCodec/av1-spec, Markdown).

Every table of the specification written as a C array (Name[ dims ] = { ... }) in a code block becomes a flattened
static readonly array of the smallest type that holds its values, with its dimensions in a comment and as a
<Name>Dims constant array. The symbolic constants come from the specification's tables of constants. The quantizer
matrices go to a binary resource instead (100,000 values): 15 levels x 2 plane types x 3344 values, one byte each.

Usage: make_tables.py <av1-spec directory>
"""
import os, re, sys

spec = sys.argv[1]
root = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
out_cs = os.path.join(root, 'NET', 'System', 'Drawing', 'Engine', 'Codecs', 'Av1', 'Av1Tables.g.cs')
out_qm = os.path.join(root, 'NET', 'System', 'Drawing', 'Engine', 'Codecs', 'Av1', 'Av1QuantizerMatrix.bin')

files = ['06.bitstream.syntax.md', '07.bitstream.semantics.md', '08.decoding.process.md', '09.parsing.process.md', '10.additional.tables.md']
text = {f: open(os.path.join(spec, f), encoding='utf-8').read() for f in files + ['03.symbols.md']}

# Constants: | `NAME` | value | rows of the symbols table (and of the semantics tables of enum values).
consts = {}
pending = []
candidates = {}
for f, t in text.items():
    for m in re.finditer(r'^\|[ \t]*`?([A-Z][A-Z0-9_]+)`?[ \t]*\|[ \t]*([^|\n]+?)[ \t]*\|', t, re.M):
        raw = m.group(2).replace('`', '').replace('\\', '').strip()
        if re.fullmatch(r'-?\d+', raw):
            consts.setdefault(m.group(1), int(raw))
        elif re.fullmatch(r'[A-Z0-9_ ()<>+*/-]+', raw):
            pending.append((m.group(1), raw))
    # Enum rows: | value | NAME or | syntax value | value | NAME (the value is the column before the name).
    # The name must be the last column of the row (rows that map a value to several names are not definitions).
    for m in re.finditer(r'^\|((?:[ \t]*-?\d+[ \t]*\|)+)[ \t]*([A-Z][A-Z0-9_]+)[ \t]*(\|[^\n]*)?$', t, re.M):
        rest = [c.strip() for c in (m.group(3) or '').split('|')]
        if any(re.fullmatch(r'[A-Z][A-Z0-9_]+', c) for c in rest):
            continue
        numbers = re.findall(r'-?\d+', m.group(1))
        candidates.setdefault(m.group(2), set()).add(int(numbers[-1]))
        consts.setdefault(m.group(2), int(numbers[-1]))

for name, values in sorted(candidates.items()):
    if len(values) > 1:
        print('CONFLICT', name, sorted(values))

def evaluate(expr):
    e = expr.strip()
    e = re.sub(r'\b([A-Z][A-Z0-9_]+)\b', lambda m: str(consts[m.group(1)]), e)
    return int(eval(e))

for _ in range(5):
    for name, raw in pending:
        if name not in consts:
            try:
                consts[name] = evaluate(raw)
            except Exception:
                pass

def evaluate_unused(expr):
    e = expr.strip()
    e = re.sub(r'\b([A-Z][A-Z0-9_]+)\b', lambda m: str(consts[m.group(1)]), e)
    return int(eval(e.replace('<<', '<<')))

# Tables: Name[ d1 ][ d2 ] = { ... } inside code blocks; brace matching.
tables = {}
for f in files:
    t = text[f]
    for m in re.finditer(r'^([A-Z][A-Za-z0-9_]*)((?:\s*\[[^\]\n]*\])+)\s*=\s*\{', t, re.M):
        name = m.group(1)
        dims_text = re.findall(r'\[([^\]]*)\]', m.group(2))
        try:
            dims = [evaluate(d) for d in dims_text]
        except Exception as ex:
            print('skip (dims)', name, dims_text, ex)
            continue
        i = m.end() - 1
        depth = 0
        j = i
        while True:
            c = t[j]
            if c == '{':
                depth += 1
            elif c == '}':
                depth -= 1
                if depth == 0:
                    break
            j += 1
        body = t[i:j + 1]
        body = re.sub(r'//[^\n]*', '', body)
        body = re.sub(r'/\*.*?\*/', '', body, flags=re.S)
        elements = [e.strip() for e in re.split(r'[{},\n]', body) if e.strip()]
        values = []
        unknown = None
        for e in elements:
            try:
                values.append(evaluate(e))
            except Exception:
                unknown = e
                break
        if unknown:
            print(f'skip {name}: unknown token {unknown}')
            continue
        n = 1
        for d in dims:
            n *= d
        if len(values) != n:
            print(f'size mismatch {name}{dims}: {len(values)} values, expected {n}')
            continue
        if name in tables and tables[name][1] != values:
            print('duplicate with different values', name)
        tables[name] = (dims, values, f)

print(len(tables), 'tables')
qm_names = [n for n in tables if n.startswith('Quantizer_Matrix')]
print('qm tables', qm_names, [tables[n][0] for n in qm_names])

def ctype(values):
    lo, hi = min(values), max(values)
    if 0 <= lo and hi <= 255: return 'byte'
    if -128 <= lo and hi <= 127: return 'sbyte'
    if 0 <= lo and hi <= 65535: return 'ushort'
    if -32768 <= lo and hi <= 32767: return 'short'
    return 'int'

def cs_name(name):
    return ''.join(p[:1].upper() + p[1:] for p in name.split('_'))

lines = ['// Copyright (c) Ice Tea Group LLC.', '',
         '// <auto-generated>', '// Generated by tools/Av1Tables/make_tables.py from the AV1 specification (AOMediaCodec/av1-spec).', '// </auto-generated>', '',
         '#pragma warning disable SA1124, SA1401, SA1516, SA1600', '',
         'namespace System.Drawing.Engine.Codecs.Av1;', '',
         '/// <summary>The constant tables of the AV1 specification, flattened in row-major order.</summary>',
         'internal static class Av1Tables', '{']
for name in sorted(tables):
    if name in qm_names:
        continue
    dims, values, f = tables[name]
    t = 'ushort' if name.startswith('Default_') and name.endswith('_Cdf') else ctype(values)
    lines.append(f'\t/// <summary>{name}[{"][".join(map(str, dims))}] ({f}).</summary>')
    body = ', '.join(map(str, values))
    lines.append(f'\tpublic static readonly {t}[] {cs_name(name)} = {{ {body} }};')
    lines.append('')
lines[-1:] = ['}', '']
lines += ['/// <summary>The named constants of the AV1 specification, with their specification names.</summary>',
          '[System.Diagnostics.CodeAnalysis.SuppressMessage("StyleCop.CSharp.NamingRules", "SA1310", Justification = "Specification names.")]',
          'internal static class Av1Const', '{']
for name in sorted(consts):
    lines.append(f'\tpublic const int {name} = {consts[name]};')
lines += ['}', '']
open(out_cs, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines))

# Quantizer matrices: [15][2][3344] in the specification.
if qm_names:
    dims, values, f = tables[qm_names[0]]
    assert min(values) >= 0 and max(values) <= 255, 'qm range'
    open(out_qm, 'wb').write(bytes(values))
    print('qm', dims, len(values))
