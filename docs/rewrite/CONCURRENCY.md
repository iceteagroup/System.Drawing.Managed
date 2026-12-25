# Concurrency audit (server use)

System.Drawing.Managed runs in server code (web applications and services): many threads, each with its own `Bitmap`,
`Graphics`, `Font`, `SvgDocument`, all day, without memory growth. The contract is the GDI+ one:

- a single `Graphics` or `Image` is not thread-safe; separate objects on separate threads are fully independent;
- objects GDI+ lets threads share (a `FontFamily` or `Font`, installed fonts, stock brushes and pens, internal caches)
  are safe for concurrent reads;
- nothing drawn or decoded for one request is ever visible to another (a new bitmap is cleared, pooled memory never
  reaches user code uncleared);
- every process-wide cache and pool is bounded, and gives memory back when the process is idle or under pressure.

This file lists every piece of shared mutable state found in `NET/` and `Shared/` (engine, metafile players, SVG
renderer included), the verdict, and what was changed. Stress tests: `tests/System.Drawing.Concurrency.Tests`
(xUnit) and the runner `tests/System.Drawing.Concurrency.Stress` (see the end of this file).

Legend: **OK** safe as is; **Fixed** a real problem fixed here; **Note** safe, with a caveat for users.

> **Superseded (December 2026): SDM keeps no pools of its own.** `LargeArrayPool`, the SVG `BufferPool`, the stroker's
> shared work buffers, the idle timer and the idle collection were removed. Bitmap memory and temporary buffers come
> from the runtime's `ArrayPool<T>.Shared` (plain allocation of the large ones was measured too: three times the Gen2
> collections, about twice the peak memory and 15-30% less throughput, so it was not kept). Only the glyph mask
> and outline caches remain (bounded, 32 MB each); they drop glyphs unused for 60 s when they next store something
> (`IdleTrimmer.Touch`), on the calling thread, with no timer. Sections 1, 2, 3-4, 36 and 37 below describe the
> removed pools and are kept as history.

## Summary table

| # | State | Where | Thread safety | Memory bound | Data-leak risk | Verdict |
|---|---|---|---|---|---|---|
| 1 | Bitmap pixel memory pool (disposed bitmaps hand memory to the next same-size bitmap) | `Engine/Pixels/PixelBuffer.cs` | lock | **4 arrays of any size** (up to 4 × 2 GB) | cleared on reuse | **Fixed**: bounded byte budget (64-256 MB, see "Large rasters"), Gen2 trim |
| 2 | `ArrayPool<T>.Shared` for large scratch (codecs, LockBits copy, ImageSampler texture, line breaker) | `Engine/Codecs/**`, `Engine/Pixels/PixelLock.cs`, `ImageSampler.cs`, `Engine/Text/Unicode/LineBreaker.cs` | yes | per thread × per size bucket + per core: unbounded with hundreds of threads and MB-sized buffers | LockBits copy cleared; other scratch internal | **Fixed**: `LargeArrayPool<T>` (≥ 1 MB) |
| 3 | SVG filter float pool `BufferPool` | `Shared/.../Svg/Filters/SvgPixelBuffer.cs` | lock | 64 MB cap, but **one dictionary key per distinct size, never removed**; never trimmed | rented buffers cleared on request | **Fixed**: empty keys removed, Gen2 trim |
| 4 | SVG blur scratch via `ArrayPool<float/int>.Shared` | `Svg/Filters/FastBoxBlur.cs`, `IntegerBlur.cs` | yes | as #2 | internal | **Fixed**: `SvgArrays` (large → bounded pool / GC) |
| 5 | `Parallel.For` in SVG filters, paint servers, layers | `Engine/Pixels/ParallelRows.cs`, `Svg/Paint/SvgPaintPixels.cs` | rows independent | — | — | **Fixed**: one parallel loop per process; serial when the pool is busy; switch to disable |
| 6 | `[ThreadStatic]` stroker scratch | `Engine/Geometry/Stroker.cs` | per thread | kept up to 1 M elements × 12 arrays (**~80 MB per thread**) | internal | **Fixed**: 8 K elements per thread, larger in a 2-slot shared pool (Gen2 trim) |
| 7 | `[ThreadStatic]` text layout / text geometry | `Engine/Text/Layout/TextLayout.cs`, `TextGeometry.cs` | per thread, reentrancy guarded | grew with the longest text ever laid out on the thread | internal (text kept until next call) | **Fixed**: not cached above 4 K code units / 16 K points |
| 8 | `[ThreadStatic]` region rasterizer | `Region.cs` | per thread | grew with the largest region | internal | **Fixed**: dropped above 256 KB |
| 9 | `[ThreadStatic]` glyph points / outline builder / LZW table / layout format | `GlyfTable.cs`, `OpenTypeFace.cs`, `TiffLzw.cs`, `TextLayoutBridge.cs` | per thread | bounded by font limits / 16 KB / tiny | internal | OK |
| 10 | Glyph outline cache (process-wide LRU, 32 MB) | `Engine/Text/OpenType/GlyphOutlineCache.cs` | one lock for every glyph of every thread | 32 MB | outlines immutable | **Fixed**: 16 shards with their own lock |
| 11 | Installed font index name maps | `Engine/Text/OpenType/FontCollectionIndex.cs` | lock per lookup; **`byFamily!` read after the lock was released: `NullReferenceException` when a face is added concurrently** | bounded | — | **Fixed**: immutable snapshot, lock-free reads |
| 12 | Layout faces cache `(face, bold, italic) → LayoutFace` | `Text/InstalledFonts.cs` | ConcurrentDictionary | **unbounded: keeps every private-font face (and its file bytes) forever** | — | **Fixed**: `ConditionalWeakTable` keyed by face |
| 13 | Font fallback chains | `Text/FontFallbackSource.cs` | ConcurrentDictionary | **unbounded** (key includes the primary face id); a string key allocated per call | — | **Fixed**: struct key, 1024 entries per style |
| 14 | Lazily parsed font tables (`kern`, `GPOS`, `GSUB`, `fvar`) | `Engine/Text/OpenType/OpenTypeFace.cs` | **flag-then-field publication without barriers** (weak memory: a reader could see the flag but not the table) | — | — | **Fixed**: `Volatile` read/write |
| 15 | Other lazy font state (`cff`, metrics, charset, post names, GPOS kern lookups, font file faces) | `OpenTypeFace.cs`, `CffTable.cs`, `PostTable.cs`, `GposTable.cs`, `FontFile*.cs` | idempotent `??=` / CAS of fully built objects | bounded | — | OK |
| 16 | `Pen.DashPattern` returned the **process-wide static array** of `DashStyle.Dash/Dot/DashDot/DashDotDot` | `Pen.cs` | — | — | **one request changing `pen.DashPattern[0]` changed every dashed pen of every thread** | **Fixed**: get and set copy (GDI+ behaviour). Also in 4.2 |
| 17 | `TextureBrush.Clone()` shared the texture description, which `GetPaint` mutates (wrap mode, transform) | `TextureBrush.cs`, `Engine/Paint/TextureDescription.cs` | **a clone used on another thread changed the original's wrap mode/transform mid-fill** | — | wrong pixels | **Fixed**: clone copies the description, shares the texels |
| 18 | Stock `Brushes.*`, `Pens.*`, `SystemBrushes`, `SystemPens`, `SystemFonts`, `StringFormat.Generic*` | `Shared/System/Drawing/*.cs` | new instance per access (immutable brushes/pens) | — | — | OK; stock brushes/pens no longer register finalizers |
| 19 | `AppContext` switch read per text call (`TypographicKerning`) | `Text/TextLayoutBridge.cs` | `AppContext.TryGetSwitch` takes a process-wide lock | — | — | **Fixed**: read once |
| 20 | Static defaults: `Graphics.DefaultStrictPixelOffset`, pixel convention / box filter switches | `Graphics.cs`, `Graphics.FillCore.cs` | atomic bool reads | — | — | Note: process-wide, set at startup |
| 21 | `FontScriptMap.Map` (public static `Dictionary`) and `GetFallbackList` arrays | `Shared/System/Drawing/Text/FontScriptMap.cs` | readers only, unless user code changes it | — | — | Note: configure at startup only. Also in 4.2 |
| 22 | `SystemFonts` (engine) index `Lazy`, `InstalledFonts` `Lazy`, `FontFamily.Families`, CSS UA sheet, SVG installed families, SVG linear table | various | `Lazy` (ExecutionAndPublication) / idempotent `??=` | bounded | — | OK |
| 23 | Immutable lookup tables (`static readonly` arrays and dictionaries never written after init: codecs, Unicode, CSS, colors, palettes) | various | read-only | fixed | palettes handed out as copies | OK |
| 24 | Process-wide immutable singletons (`ImageFormat.*`, `FrameDimension.*`, codec options `Default`, `TextLayoutFormat.Default/Typographic`, `SvgRenderServices.Default`, `ComputedStyle` records) | various | never mutated (checked) | — | — | OK |
| 25 | Image raster lazy creation, `Graphics` attach count | `Image.cs` | lock | — | — | OK |
| 26 | Finalizers (`Brush`, `Pen`, `Font`, `Matrix`, `GraphicsPath`, `Region`, `Graphics`, `Image`, ...) | — | `Dispose(false)` only sets flags; `Graphics` detaches from its image under the image's lock | — | finalizers never pool memory (only `Dispose(true)` releases a raster) | OK |
| 27 | Pixel memory released while still referenced | `Image.Dispose`, `PixelBuffer.Release` | — | — | the raster is pooled only when no `Graphics` and no lock hold it; `TextureBrush` copies texels; `Clone`/`Bitmap(Image)` copy | OK |
| 28 | Metafile players (WMF, EMF, EMF+) | `Imaging/Metafiles/**` | per-playback state; static tables read-only | — | — | OK |
| 29 | SVG document model during rendering | `Svg/**` | styles resolved at load; rendering keeps its state in a per-render context | — | — | OK: one `SvgDocument` can be rendered by several threads at once (tested) |
| 31 | Glyph decoding state (TrueType points, CFF/CFF2 charstring interpreter, outline builder) and the TrueType hinting interpreter | `Engine/Text/OpenType/GlyfTable.cs`, `CffTable.cs`, `OpenTypeFace.cs`, `Hinting/TrueTypeInterpreter.cs` | per call (`CharStringInterpreter` per glyph) or `[ThreadStatic]` with a reentrancy guard (`TrueTypeInterpreter.Rent`) | per-thread interpreter dropped above 64 K elements | glyph programs start from an immutable per-size snapshot | OK (tested: one parsed face, 16 threads, TrueType and CFF, hinted and unhinted). Released 4.2 shares one hinting interpreter per font and fails here |
| 32 | JPEG codec planes (decoder sample/coefficient planes, pinned; encoder coefficients) | `Engine/Codecs/Jpeg/JpegDecoder.cs`, `JpegEncoder.cs` | per call | new LOH/POH arrays per image | internal, fully overwritten | **Fixed**: pooled (`RentPinned` / `RentExact`); the decoder now keeps rings of three MCU lines and 2 MB pooled coefficient chunks (`JpegCoefficientStore`, cleared when rented) |
| 33 | Hinting snapshots (font and control value program results per face, size and mode) | `Engine/Text/OpenType/Hinting/HintingFace.cs` | lock per face; snapshots immutable, copied into the interpreter per glyph program | 24 sizes per face (a few KB each), released with the face | none: a glyph depends only on (glyph, size, mode) | OK (new) |
| 34 | JPEG files decoded on first use: the file bytes, the full decode, the last reduced decode of `DrawImage` | `Image.cs`, `Imaging/DeferredJpeg.cs` | header facts immutable; full and reduced decodes created under the image lock, published with `Volatile`; the file's owners counted, added under the lock of the image that hands it on | the file (pooled array from 85 000 bytes, back to the pool when the last owner is decoded or disposed) until the full decode; one reduced raster (at most 1/4 of the pixels) | file never changes; the decoder never reads past the file length in a reused array | OK (tested with draws, pixel reads, clones, decodes and disposals of one pending image on 12 threads) |
| 36 | Idle memory of every pool and cache above (large arrays, stroker shared slots, SVG filter pool, glyph outline and mask caches) | `Engine/Memory/IdleTrimmer.cs` | one timer for all pools; sweeps take each pool's own lock | **kept until the next Gen2 GC, which a quiet server may never see** (up to 64-256 MB of arrays + 64 MB of SVG floats + 40 MB of glyphs) | — | **Fixed**: idle timer, see "Idle release" |
| 37 | Large rasters of decoded photos and their copies (full JPEG decode, thumbnails, the file bytes) | `Engine/Memory/LargeArrayPool.cs`, `Engine/Pixels/ImageSampler.cs`, `Imaging/DeferredJpeg.cs` | as #1, #2, #34 | **a 104 MB raster was never pooled (over the 64 MB budget: two Gen2 GCs per decode); a 36 MB raster and the 48 MB sampler copy of a thumbnail evicted each other on every call; every load copied the file** | as #1, #34 | **Fixed**: budget scaled with memory, row-wise sampler conversion, pooled file bytes, size classes for bitmap memory, 256 arrays per type (JPEG coefficient chunks), collection after the idle release (on by default); see "Large rasters" |
| 30 | Shared `Bitmap` as `DrawImage` source on several threads | `Graphics.DrawImage.cs`, `ImageSampler.cs` | read-only access to the pixels | — | — | OK (tested; GDI+ throws "object is in use" instead) |
| 35 | Text shaping: GSUB/GPOS lookup cache of a face, shape plans per face and script, per-thread shaper (glyph buffer, lookup engine) | `Engine/Text/OpenType/LayoutTable.cs`, `Engine/Text/Shaping/ShapePlan.cs`, `TextShaper.cs` | lookups published with `Volatile` (the cache held a nullable struct: a reader could see `HasValue` before the subtables); plans in a `ConditionalWeakTable` per face under a lock; shaper `[ThreadStatic]`, reentrancy guarded | plans: a few per script and face, released with the face; shaper buffers dropped above 4 K glyphs; the layout's cluster glyphs counted in its 4 K limit | glyph buffers internal, cleared per run | OK (tested: `shaping` workload of the stress runner and the concurrency tests) |
| 37 | `ImageAnimator`: animated images, their frame clocks and handlers; one timer | `NET/System/Drawing/ImageAnimator.cs` | one lock for the image table; handlers raised outside it; a per-image lock serializes frame changes | the timer exists only while an image is animated; an image is dropped by `StopAnimate` (last handler), at the end of its loops, or at the next tick after `Dispose` | handlers get only their own image; `UpdateFrames()` changes every animated image's frame (see details) | OK (new; tested: injected clock, real timer lifetime, 16 threads, `gif` stress workload, the runner checks that no image and no timer remain) |
| 38 | Animated GIF frames (`GifFrameSource`: file bytes, composition canvas) | `Engine/Codecs/Gif/GifDecoder.Frames.cs`, `Imaging/ImageFrameProvider.cs` | one lock per source (shared by an image and its clones) | per image: the file, one canvas (W × H × 4) and, when a frame uses "restore to previous", one saved canvas; independent of the frame count | frames are new buffers owned by the image | OK (new; see details) |
| 39 | Icons: `SystemIcons` instances (created once, published with `Interlocked.CompareExchange`), the chosen image of an `Icon` | `NET/System/Drawing/SystemIcons.cs`, `Icon.cs` | an icon decodes its image in the constructor and never changes it; `Dispose` of a shared system icon is ignored | ten shared icons (32 x 32 images plus their ICO files, about 25 KB each) | `ToBitmap` and stock icons return copies | OK (new; tested: `icons` workload of the stress runner, 16 threads in `tests/System.Drawing.Icons.Tests`) |
| 40 | `FontRegistry`: registered files, family names, aliases; the installed font index they extend; fallback chain caches | `NET/System/Drawing/Text/FontRegistry.cs`, `FontCollectionIndex.cs`, `FontFallbackSource.cs`, `FontFamily.cs` | registrations under one lock; names and aliases are immutable snapshots read without locks; the index publishes new name maps (version counter for the family lists); fallback chains keyed by a generation that every registration changes | grows only with what the application registers (a file once; memory fonts are copied and kept) | none: fonts are application-wide by design | OK (new; tested: 12 registrations while 16 threads draw text, `fontregistry` stress workload) |
| 41 | `BufferedGraphicsManager.Current` (one context per process) and the buffer a `BufferedGraphicsContext` keeps | `NET/System/Drawing/BufferedGraphics*.cs` | `Allocate`, `Invalidate`, `Dispose` and buffer release under the context lock; a buffer in use is never handed out twice (concurrent requests get temporary buffers); one `BufferedGraphics` is used by one thread | one kept buffer up to `MaximumBuffer` (225 x 96 by default) per context; larger ones are temporary; bitmap memory from the pool | a reused buffer is cleared before it is handed out | OK (new; tested: `Current` on 8 threads, `buffered` stress workload) |
| 42 | SVG renderer memory: per-render scratch (scratch paths, engine drawing state), per-element paint-server answers, pooled coverage, filter, blur and loader buffers | `Shared/System/Drawing/Svg/Rendering/RenderContext.cs`, `EngineDrawing.cs`, `Paint/SvgPaintServer.cs`, `Dom/SvgElement.cs`, `Dom/SvgAttributeMap.cs`, `Filters/*`, `Dom/SvgXmlLoader.cs` | scratch per render (one thread); element answers immutable, published with `Volatile` (a race computes twice); pools as #1-#4 | scratch dropped with the render; one small record per paint-server element; nothing else kept on the document | none: scratch paths are emptied when given back, pooled arrays fully written or cleared | **Fixed** (new): 4-stress SvgRender × 16 peak working set 1172 → 673 MB (workstation), 1567 → 866 MB (server GC); see "SVG renderer memory" |

## Details

### 1. Bitmap memory reuse pool

`PixelBuffer.Release()` (called by `Image.Dispose` when no `Graphics` still draws into the image) kept up to four
released arrays of any size in a `List<byte[]>`; the next buffer of the same length took one and cleared it. Thread
safety and clearing were right, but the pool could keep four arrays of up to 2 GB each forever, and nothing gave the
memory back when the process went idle.

Now the arrays go to `Engine/Memory/LargeArrayPool<byte>` (`RentExact` / `ReturnExact`):

- process-wide budget of pooled bytes for all element types together (`LargeArrayPool.MaxPooledBytes`, by default
  16 MB with the workstation GC and, with the server GC, 1/32 of the memory available to the GC, 64-256 MB (64 MB
  until round 3, see #37), `AppContext` data `System.Drawing.Managed.MaxPooledBytes` to change it, 0 to disable
  large pooling);
  at most 32 arrays per element type; the oldest arrays are dropped first;
- dropped by the idle timer once not reused for 10 s (see "Idle release" below), without any collection;
- also trimmed by a Gen2 GC callback: arrays not reused for two Gen2 collections and for at least 10 s
  (`LargeArrayPool.MinIdleMilliseconds`) are dropped, everything is dropped when the GC reports a high memory load.
  The idle time was added in round 3: Gen2 collections can come several times per second (large-object
  allocations, induced collections such as BenchmarkDotNet's between iterations), and the collection count alone
  dropped arrays reused every few hundred milliseconds (Processing Rotate/Skew reallocated 3-6 MB per draw);
- a double return is ignored (the array is already pooled), so two renters can never share an array;
- bitmap memory is pooled from 85 000 bytes (the large-object-heap threshold: below it allocation is cheap and does
  not count towards Gen2 collections);
- a reused bitmap array is cleared before use (`RentExact(length, clear: true)`), as GDI+ guarantees for new bitmaps.
  Measured (`new Bitmap` + `Graphics` + `Dispose`, single thread): 1024 × 768 0.14 ms with reuse and clear vs 0.10 ms
  without the pool, but without the pool every such bitmap triggered a Gen2 collection (200 in 200); 1920 × 1080
  0.34-0.39 ms vs 1.07-1.10 ms; 4000 × 3000 1.8 ms vs 7.6-8.2 ms. Clearing is far cheaper than a fresh
  large-object-heap allocation and its page faults.

### 37. Large rasters (JPEG decode memory)

The Windows benchmarks showed SDM's `JpegDecode` (five files, the largest 7200 × 4800) allocating 105.7 MB per
operation and `LoadResizeSave` 6.5 MB; a 4000 × 3000 JPEG thumbnailed with `GetThumbnailImage` (no EXIF thumbnail)
allocated about 85 MB per call. Measured on 58e6c5a with `GC.GetAllocatedBytesForCurrentThread` around each operation
(best of 5 after 2 warm-ups, workstation GC) and the runtime's `GCAllocationTick` events grouped by type and size:

| Operation | MB/op | Where the bytes went |
|---|---|---|
| `JpegDecode` (5 files) | 105.67 | 98.9 MB: the 7200 × 4800 24 bpp raster (103.7 MB), **larger than the 64 MB budget, so never pooled**: 2 Gen2 GCs per decode (198 in a loop of 100); 5.1 MB: the copy of the file (`Bitmap(Stream)` reads the stream into a new array); the decoder planes and coefficient chunks already came from the pool |
| `LoadResizeSave` (4 photos, 4 cores) | 13.14 | 11.7 MB: the four file copies; the rasters (35-54 MB) and decoder planes came back from the pool |
| `GetThumbnailImage(160, 120)` of a 4000 × 3000 file | 84.7 | **48 MB: `ImageSampler`'s 32 bpp copy of the whole 24 bpp raster** (the default bilinear filter, `Bitmap(Image, w, h)`); 36 MB: the raster. Both are more than a quarter of the budget ("huge" arrays, which only displace each other) and together more than the budget: each evicted the other on every call, so neither was reused; 2.1 MB: the file copy |

`Image.Dispose` did give the raster back (`PixelBuffer.Release`); LockBits in the native format does not copy. Three
changes:

- **Budget scaled with the machine** (server GC; see "Desktop budget" below for the workstation GC).
  `LargeArrayPool.MaxPooledBytes` defaults to 1/32 of
  `GCMemoryInfo.TotalAvailableMemoryBytes` (physical memory, or the container or `GCHeapHardLimit` limit), at least
  64 MB and at most 256 MB: 64 MB up to 2 GB, 128 MB at 4 GB, 256 MB from 8 GB (the GitHub Windows runners and this
  VM have 16 GB). The `AppContext` value `System.Drawing.Managed.MaxPooledBytes` still overrides it. The per-array
  rules are unchanged: an array larger than the budget is never pooled; one larger than a quarter of it (64 MB at
  256 MB) only takes the place of other such arrays.
- **No full-size sampler copy.** An unrotated nearest-neighbour or bilinear draw of a source that is not
  premultiplied 32 bpp (every JPEG) now converts the at most two source rows each destination row reads, when it
  reads them (as the separable filters already did): same conversion, identical pixels (tested against a
  premultiplied copy for every wrap mode, scales 0.4-25, partial spans, rows in random order; the fixed-point overflow
  fallback still copies). This also speeds up such draws (3000 conversions → 240 for the thumbnail).
- **Pooled file bytes.** `Bitmap(string)`, `Bitmap(Stream)`, `Image.FromFile` and `Image.FromStream` read a JPEG file
  of 85 000 bytes or more from a seekable stream into a `LargeArrayPool<byte>.Rent` array (`CodecInput.TryReadPooled`,
  `ImageCodecs.DecodePooledJpeg`); other data still gets an exact-length array. `DeferredJpeg` counts its owners: the
  image and every clone made before its full decode (`Image.TryShareDeferred` adds the owner under the image lock, so
  a concurrent full decode cannot give the bytes back in between). The last owner to be decoded at full size or
  disposed returns the array; a finalized image never does (the array is left to the GC). The decoder stops at the
  file length, so whatever a reused array holds after it is never read (tested: a small file read into an array that
  held a larger one decodes like the file alone).

After (same measurement):

| Operation | Before MB/op | After MB/op |
|---|---|---|
| `JpegDecode` (5 files) | 105.67 | **0.75** |
| 7200 × 4800 file alone | 104.13 | 0.18 |
| `LoadResizeSave` (4 photos) | 13.14 | **1.48** |
| `GetThumbnailImage(160, 120)` of 4000 × 3000 | 84.7 | **0.26** |

Decode, LockBits and dispose loop, 100 iterations, single thread, no induced GC, then 20 s idle:

| File | MB allocated per op | Gen2 GCs | Peak working set | Working set 20 s after the loop (no GC) |
|---|---|---|---|---|
| 4000 × 3000 (2.2 MB file) | 2.66 → 0.56 | 5 → 3 | 160 → 95 MB | 114 → 95 MB |
| 7200 × 4800 (5.3 MB file) | 104.13 → 1.23 | **198 → 0** | 161 → 205 MB | 159 → 202 MB |

The 7200 × 4800 loop now keeps one 104 MB raster in the pool instead of collecting it twice per decode: the peak is
one raster higher and the time per decode is the same (147-164 ms, noise). The idle timer drops the pooled
references after 10-15 s, but the GC returns the memory only at its next collection, which an idle process does not
run (the managed heap was 158 MB after 20 s idle, 11 MB after one collection; the working set stays committed until
the GC decommits it, as for any freed managed memory). An induced collection after the idle drop was tried and left
out: an optimized `GC.Collect` emptied the heap but did not lower the working set, and a blocking one is not
something a library should do inside a server.

Concurrent workers (the process-level memory suite of the benchmark branch, `memory`: one process per case, workers
on dedicated threads, every operation loads, processes and disposes its own images; peak working set sampled every
10 ms). The first version of this change made LoadResizeSave on 16 workers worse (peak 1.57-1.90 GB against
0.74-1.68 GB): the allocation profile (`GCAllocationTick` by type and size, `GCMemoryInfo` per generation) showed
803 allocations of 2 MB `short[]` per 256 operations, the pinned coefficient chunks of progressive JPEGs (26 per
5000 × 3500 photo). The pool kept at most **32 arrays per element type**, so with several progressive decodes at
once most chunks were dropped on return and reallocated on the pinned object heap: 1.6 GB of garbage that only the
few Gen2 collections reclaimed. Two fixes:

- the per-type cap is now 256 arrays (the byte budget still bounds them);
- **size classes for bitmap memory**: a raster rents with `LargeArrayPool<byte>.RentAtLeast`, which takes a pooled
  array up to 20% longer than needed or allocates one rounded up to its size class (1/16 of the power of two above:
  at most 12.5% more), and clears all of it. `PixelBuffer` keeps its own length (Stride × Height): `Span` and
  `Memory` are sliced to it, `Clone` copies the span, and the decoders that used the array length (GIF fill, ICO
  alpha check, TIFF size estimate, WebP copies) use the span. Before, a raster was reused only at its exact length,
  and eight photo sizes rarely matched. Tests: a bitmap in a longer pooled array whose tail held 0xC3 gives
  identical PNG, BMP, JPEG, LockBits, Clone, RotateFlip and DrawImage results and leaves the tail zero (24 bpp,
  32 bpp, 8 bpp indexed); nearby photo sizes share an array; the pool keeps up to the budget of 2 MB chunks.

Time suites (BenchmarkDotNet, base → now, three alternating runs at load 1.5-2.5, medians): LoadResizeSave
327 → 335 ms, MapRender 32.4 → 32.1 ms, Processing Resize 10.9 → 11.3 ms, Rotate 62.8 → 60.6 ms, Throughput
LoadResizeSave × 2 49.0 → 49.5 ms, × 4 59.6 → 61.0 ms, DrawText Plain 0.68 → 0.65 ms: within the noise.

Results (3 runs each, base 58e6c5a → now, workstation GC): LoadResizeSave × 16 835-1415 → **871-894 MB**
(managed MB/op 10 → 3.4, Gen2 11-16 → 5), × 4 412-452 → 269-300 MB; JpegDecode × 16 1773-1983 → 1150-1211 MB,
× 4 405-486 → 320 MB. The full suite (memory-report of the benchmark branch, workstation GC, one run):

| Peak working set, MB | × 1 | × 4 | × 16 |
|---|---|---|---|
| LoadResizeSave: base → now | 123 → 115 | 482 → 267 | 1262 → **857** |
| JpegDecode (5616 × 3744): base → now | 129 → 113 | 406 → 321 | 1927 → **1151** |

The comparison with other imaging libraries is in the benchmark suite's memory report (outside this repository).

Server GC (`DOTNET_gcServer=1`, the ASP.NET Core default; 4 heaps on this VM), same suite, peak working set MB,
base → now: LoadResizeSave × 1/4/16 128 → 117, 395 → 291, 968 → **812**; JpegDecode 129 → 114, 491 → 321,
2567 → **1216**.

**Desktop budget.** With the workstation GC (desktop applications, games, tools) the default budget is 16 MB, not
the scaled 64-256 MB: what the pool holds is memory the process does not give back while it draws, and a window's
drawing reuses buffers of a few megabytes. Measured with a WPF NT dashboard (1600 x 1000 window, same run): 419 MB
resident with the scaled budget, 351 MB with 16 MB. The server GC keeps the scaled budget, and every figure in this
section was measured with it.

**One array beside the budget.** A raster larger than the whole budget (a decoded 12-megapixel photo is 48 MB, a 4K
canvas 33 MB) can never be pooled within it, so the pools keep one such array for the process beside the budget: the
one returned last, at most 256 MB (`System.Drawing.Managed.MaxOversizedPooledBytes`; 0 keeps none), dropped by the
same idle rules. Measured with a 4000 x 3000 PNG decoded and scaled down 12 times in a row (workstation GC, 16 MB
budget): without that array every decode allocated its 48 MB anew, the process peaked at 361 MB, ran 10 Gen2
collections and stayed at 225 MB afterwards, because the pool had nothing to drop when it went idle and so nothing
gave the memory back; with it the peak is 151 MB, 3 Gen2 collections, and 56 MB about 13 s after the last decode. A
workstation-GC process that works on several large rasters at once (a batch converter with parallel decodes) should
still set `System.Drawing.Managed.MaxPooledBytes` to what the tables above were measured with (64 MB or more).

**Collection after the idle release** (`System.Drawing.Managed.CollectAfterIdleRelease`, on by default;
threshold `System.Drawing.Managed.CollectAfterIdleReleaseBytes`, 32 MB). The idle timer drops the pooled arrays
10-15 s after their last use, but an idle process runs no collection, so the memory stays committed: SDM kept its
peak working set after 60 s of idling in every case above, the native libraries (SkiaSharp, Magick.NET) give theirs
back at once. With the switch, the sweep that dropped at least the threshold since the last such collection runs
one `GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true)` on the timer's thread-pool thread
(aggressive mode also decommits the freed memory; the optimized mode tried first emptied the heap but kept the
working set). Working set after 60 s idle, MB, off → on:

| Workload × workers | Workstation GC | Server GC |
|---|---|---|
| LoadResizeSave × 1 / × 4 / × 16 | 115 → 48, 267 → 50, 857 → **51** | 117 → 45, 291 → 47, 812 → **49** |
| JpegDecode × 1 / × 4 / × 16 | 113 → 45, 321 → 45, 1151 → **49** | 114 → 45, 321 → 46, 1216 → **49** |
| MapRender × 4 / × 16 | 186 → 64, 428 → 84 | 188 → 64, 564 → 85 |
| SvgRender × 16 | 1153 → 76 | 1561 → 95 |
| DrawText, SvgRender × 1 / × 4 (less than 32 MB pooled) | unchanged | unchanged |

The collection itself took 89 ms (workstation) and 77 ms (server GC) after LoadResizeSave × 16 with a 1 GB heap of
garbage and little live data. It is on by default (decided after the Windows memory comparison, where SDM was the
only library that kept about 1 GB after 60 s of idling): an idle server should give back the memory of its last
burst. It is a process-wide blocking collection, run only after SDM's pools went idle and dropped at least the
threshold; a host whose other work keeps a large heap, or that never wants a collection it did not start, turns it
off in the runtimeconfig (`"System.Drawing.Managed.CollectAfterIdleRelease": false`). At most one collection runs per idle period: the
count of dropped bytes starts again from zero and only grows when pooled arrays are dropped again.

**Quiet desktop process** (`IdleTrimmer.ReleaseIfQuiet`). A window that was drawn and then left alone keeps two
memory the idle release above never touches: the C library keeps the memory the JIT compiler and the type
loader freed (glibc returns only the top of its main heap by itself). The idle timer therefore watches for a whole
period in which no pool or cache stored anything (large buffers, new glyphs; a blinking caret stores nothing):

- at the first such sweep (5-10 s after the last drawing) it calls `malloc_trim(0)` (Linux with glibc; 2 ms);
- 6 sweeps into the quiet time (30-35 s), or when the timer stops, it trims the native heap again (the runtime
  compiles the methods of the last burst at the optimizing tier for some seconds more).

It runs no garbage collection.

Nothing more happens until something is stored again. Measured with the WinForms NT AllControls window (17 pages,
1196 x 799, headless, .NET 10, 30 repaint passes, then 45 s idle), resident MB: 192 before, 172 with the two trims.
`System.Drawing.Managed.TrimNativeHeapWhenIdle` = false turns the trims off. musl has no `malloc_trim`.

**SVG rendering memory**: see "### 42. SVG renderer memory" below (the 54 MB per render and the 57 MB kept alive per
concurrent render measured here were the renderer's per-element objects and its full-size float buffers).

Policy for very large rasters:

- **The pool only holds idle arrays.** Live images are never counted: a server decoding P photos at once holds P
  rasters whatever the pool does (16 × 36 MB = 576 MB for 4000 × 3000 at 24 bpp; 16 × 104 MB = 1.6 GB for
  7200 × 4800). The pool adds at most its budget, only while requests keep coming, and nothing 10-15 s after the last
  one (everything at once when the GC reports high memory load).
- **Why pool rasters at all** instead of letting arrays above some size bypass the pool: every large-object-heap
  allocation counts towards the next Gen2 collection; without reuse the 7200 × 4800 decode ran two Gen2 collections
  each (198 per 100), and a Gen2 collection of a server heap of several GB is the expensive kind. Clearing a reused
  array (GDI+ guarantees cleared new bitmaps; `RentExact(clear: true)`) is far cheaper than a fresh allocation and
  its page faults (#1).
- **Why a cap, and why this one**: retention. 256 MB keeps five 4000 × 3000 32 bpp rasters (48 MB) or two
  7200 × 4800 ones, which covers a steady stream of photo requests on a few cores; with 16 parallel 4000 × 3000
  requests, the 11 rasters above the cap go to the GC as before. 1/32 of the memory keeps the worst-case idle
  retention at about 3% of the machine (64 MB on 2 GB containers, where a 104 MB raster is not pooled at all).
- **Arrays above the budget bypass the pool** (as before): on a 2 GB container a 7200 × 4800 photo costs its Gen2
  collections, which is the right trade on a machine that cannot afford to keep 104 MB idle.

Correctness of the returns (re-checked for this change): `Image.Dispose(true)` returns the raster only when no
`Graphics` draws into it and it is not locked (`PixelBuffer.Release`); a lock's copy buffer is returned by
`UnlockBits`; `Clone` and `Bitmap(Image)` copy pixels (a pending JPEG's clone shares the immutable file as one more
owner); `TextureBrush` copies its texels; the conversion to a System.Drawing.Common image encodes from the pixels; a
full decode drops (does not pool) the reduced raster, which a concurrent draw may still sample; `Dispose` pools the
reduced raster as before. Tests: `DeferredJpegTests` (clones outliving the original in every order, with the pool
churned in between; stale array tails; 12 threads cloning, decoding and disposing one pending image),
`MemoryTests.RepeatedJpegLoadsReuseTheFileTheRasterAndTheDecoderBuffers` (warm load, LockBits, thumbnail and dispose
allocate less than half the file or raster), `MemoryTests.DefaultBudgetScalesWithAvailableMemory`,
`SeparableSamplerTests.NearestAndBilinearRowsConvertedOnDemandMatchCopiedTexels`; the stress runner's `photo`
workload (pooled file bytes, thumbnails without an EXIF thumbnail, clones decoded after the original was disposed,
default bilinear DrawImage).

### 36. Idle release

Before, every pool trimmed only after Gen2 collections (`Gen2GcCallback`). A server that rendered one burst of large
images kept the burst's buffers (up to the 64 MB budget, plus the SVG filter pool and the glyph caches) until the next
Gen2 collection, and a quiet server may not see one for hours. Now `Engine/Memory/IdleTrimmer` gives the memory back
by time:

- **One timer for the process**, a `System.Threading.Timer` (the runtime's shared timer queue: no thread of its own;
  the callback runs on the thread pool, created with execution-context flow suppressed so it never holds a request's
  async locals). Period **5 s**. It is **started by the first store into an empty pool** (`IdleTrimmer.Arm`, two
  volatile reads when it already runs) and **stopped by the first sweep that finds every pool empty**: an idle process
  with nothing pooled has no timer and no thread. A store racing with the stop is handled Dekker-style (the store
  publishes an "armed" flag before it reads the timer; the sweep removes the timer before it reads the flag), tested
  with 8 threads returning arrays while the timer stops and starts every millisecond.
- **Each pool drops what was not used for its idle time** (time since the item was last returned or hit):

  | Pool | Idle time | Notes |
  |---|---|---|
  | `LargeArrayPool<T>` (all large scratch, bitmap memory, JPEG planes and coefficient chunks) | 10 s (`LargeArrayPool.MinIdleMilliseconds`, `AppContext` data `System.Drawing.Managed.PoolIdleMilliseconds`, at least 1 s) | per array; the same value as the Gen2 rule |
  | Stroker shared slots (2 × up to 12 MB) | 10 s | per slot |
  | SVG filter `BufferPool` (64 MB) | 10 s since the last array was given back | whole pool (it already cleared all at once after Gen2); .NET only, net48 keeps the Gen2 rule |
  | Glyph outline cache (32 MB) and glyph mask cache (32 MB, `AppContext` data `System.Drawing.Managed.GlyphMaskCacheBytes`), shared instances | 60 s | per entry (the outline cache from its least recently used end); a hit stamps the entry with the clock of the last sweep (a volatile read, no clock call per glyph) |

  So an idle process holds no pooled arrays 10-15 s after its last request, and no cached glyphs 60-65 s after its
  last text.
  The GC returns the dropped memory at its next collection, which an idle process does not run; so by default
  (`System.Drawing.Managed.CollectAfterIdleRelease`, can be turned off) one aggressive collection runs after a sweep
  that dropped at least 32 MB (see "Large rasters").
- **Steady and bursty load keep their buffers**: an array reused at least every 10 s is never dropped (a test drives a
  request every 2 s for 10 simulated minutes with a sweep every 5 s: the same array instance throughout), and a burst
  after a pause shorter than 10 s finds its arrays. The Gen2 rule and the memory-pressure rule are unchanged.
- **Not timed (bounded, released with their owner)**: hinting snapshots (per face), shaping plans and GSUB/GPOS
  lookups (per face, `ConditionalWeakTable`), per-thread scratch (`[ThreadStatic]`, capped small), deferred JPEG data
  and reduced rasters (per image).
- Tests: `IdleTrimTests` (injectable clock `IdleTrimmer.Clock`, sweeps driven by hand: idle drop at exactly the idle
  time with no collection, steady load without reallocation, glyph caches and SVG pool; real timer start and stop;
  concurrent returns while the timer stops). The stress runner watches the pools for `--idle` seconds (default 20)
  after the last phase without inducing a collection and fails when more than 1 MB is still pooled.

Measured (stress runner, no induced collection and 0 Gen2 collections while idle, pooled MB sampled every 2.5 s):

| Run | End of work | 2.5-12.5 s idle | 15 s | 50 s | 55 s and after |
|---|---|---|---|---|---|
| 1/4/16 threads × 20 s + leak check, this change | 57.4 MB pooled, 1.0 MB glyphs | 57.4 / 1.0 | **0** / 1.0 | 0 / 0.07 | **0 / 0, timer stopped** |
| 4 threads × 5 s, base commit | 19.8 MB pooled, 1.1 MB glyphs | 19.8 / 1.1 | 19.8 / 1.1 | — | 19.8 / 1.1 at 40 s (until a Gen2 GC) |

Heap after a full GC in the long run: 134 MB at the end of the work, 74 MB after the 75 s idle period.
The benchmark suite (branch 42/benchmarks, base commit vs this change, alternating runs at load average 1.3-1.8;
the machine is shared, so single runs vary by ±15%) shows no slowdown and identical allocations. Best of 4 runs:
LoadResizeSave 303.3 vs 309.6 ms; ComplexVector 120.7 vs 127.7 ms (base runs 120.7-138.8, new 127.7-132.5);
Processing Resize 10.33 vs 10.39 ms, Rotate 59.3 vs 58.6 ms, Skew 46.8 vs 47.6 ms. A second LoadResizeSave series
(10 iterations each, three rounds): base 331.7 / 377.5 / 333.9 ms, new 371.1 / 356.8 / 326.0 ms, and the new build
with the idle drop turned off (`PoolIdleMilliseconds` = 10^8) 341.1 / 321.6 / 346.2 ms: within the noise. Steady
load reuses each pooled array every few hundred milliseconds, far below the 10 s idle time, so the timer drops
nothing during a run; its 5 s sweep takes each pool's lock for microseconds.

### 2. `ArrayPool<T>.Shared` for large buffers

`ArrayPool<T>.Shared` keeps, per size bucket, one array per thread plus a few per core, and trims them only after
Gen2 collections with an age policy. Buffers here are often megabytes (a 1920 × 1080 PNG row buffer, a LockBits copy,
an `ImageSampler` texture conversion of a whole image, GIF index buffers), so a web server with hundreds of threads
could hold several gigabytes in per-thread slots. All engine call sites now use `LargeArrayPool<T>.Rent/Return`, which
forwards arrays under 1 MB to `ArrayPool<T>.Shared` (cheap per-thread caching for small sizes) and keeps larger ones
in the bounded pool above (rounded up to 1/8 of their power of two so close sizes share arrays). Each call site was
checked for a single return per rent (try/finally or a dispose flag); `PixelLock` clears its copy before the user sees
it (GDI+ leaves a write-only buffer uninitialized; SDM clears it so that it never shows another bitmap's pixels).

### 3, 4. SVG filter pools

`BufferPool` (exact-length float arrays, 64 MB cap) is now trimmed after Gen2 collections when nothing was given back
in between, and removes a size's stack when it becomes empty (a long-running server sees thousands of distinct sizes).
The blur scratch arrays use `SvgArrays`: `ArrayPool.Shared` under 1 MB, otherwise `BufferPool` (floats) or plain
allocation (integers). The SVG code also builds for net48, so it has its own small Gen2 callback.

### 5. `Parallel.For` inside a render

Large filters, paint servers and layer conversions ran rows with `Parallel.For`. Under server load every request did
that at the same time: oversubscription, a flooded thread-pool queue (delaying the server's own work items) and no
gain because all cores are already busy. `ParallelRows` now allows one parallel loop per process (an `Interlocked`
gate), runs serially when the thread pool has queued work (`ThreadPool.PendingWorkItemCount > 0`), caps the degree of
parallelism at the core count, and can be turned off with the `AppContext` switch
`System.Drawing.Managed.DisableParallelRendering`. Nested loops always run on the calling thread. Results are
identical either way (each row or column writes only its own pixels).

`DrawImage` resamples large images the same way (`Compositor.Parallel.cs`). The shape is rasterized once; blocks of rows
of its coverage are then sampled and blended by workers that each have a compositor and a sampler of their own and share
the texels (`ImageSampler.Fork`). The decision uses the destination area left by the clip times a cost per pixel for the
interpolation mode, so a large image drawn through a small dirty region stays on one thread. A draw also stays on one
thread while other large image draws occupy a quarter of the cores or more. With two bicubic enlargements at once on four
cores, splitting them lowered the median latency (110 to 65 ms) but raised the 95th percentile (120 to 180 ms); with the
limit, throughput and latency of two, four and eight concurrent draws are those of the serial code within run-to-run
noise. An image drawn onto itself without a copy of its texels depends on the row order and always runs serially.

### 6-9. Per-thread scratch

`[ThreadStatic]` caches are the right tool for single-threaded speed but multiply by the thread count. Each cache
now drops buffers above a small size when they are handed back:

| Cache | Kept per thread | Larger buffers |
|---|---|---|
| Stroker work arrays | 8 K elements per array (about 0.8 MB worst case) | up to 128 K elements in a 2-slot process-wide pool, cleared after Gen2 collections; beyond, garbage |
| `TextLayout` | 4 K code units, glyphs or lines | garbage |
| `TextGeometry` | 16 K points per contour list | garbage |
| Region query rasterizer | 256 KB | garbage |
| `GlyfTable` points, outline builder | bounded by the font limits (one glyph) | — |
| TIFF LZW table | 16 KB | — |

The stroker keeps its long-path speed: a 10 000-segment stroke still allocates 348 KB per call (as before), because
its large buffers come back from the shared slots.

### 10. Glyph outline cache

The process-wide 32 MB LRU took one lock for every glyph drawn or measured by every thread. It is now split into 16
shards by key hash, each with its own lock, LRU list and 1/16 of the capacity; hit and miss counters are `Interlocked`.
Caches under 1 MB (tests) keep a single shard and exact LRU order.

### 31, 33. TrueType hinting

The interpreter (`TrueTypeInterpreter`) is mutable working state: stack, control value table, storage area, twilight
and glyph zones, graphics state, call frames. It is never shared: `Rent` hands out the calling thread's instance, or a
new one when that instance is in use (a glyph program cannot reenter, but a caller might). The font program and the
control value program run once per (face, pixels per em, hinting mode) and their result is frozen into an immutable
`HintedSize` snapshot (scaled and adjusted control values, storage, twilight zone, graphics state, function and
instruction definitions). Before every glyph program, and before every component program of a composite, the
interpreter copies the control values, the storage area and the twilight zone from the snapshot and starts from its
graphics state. A hinted outline therefore depends only on (glyph, size, mode): never on the glyphs hinted before it,
on another thread, or on the order of the requests (tested with a glyph program that writes the storage area, and
with 16 threads comparing every result with the single-threaded one). The released 4.2 shared one
interpreter per font between threads and drew wrong or broken glyphs under load.

Each face keeps at most 24 snapshots (LRU, under a lock per face); hinted outlines go to the sharded outline cache
(32 MB) under (face, glyph, exact size, mode) and glyph masks to the mask cache (32 MB) with the hinting mode and size
in the key. Limits per glyph: 400 000 instructions (all components together), 64 nested calls, the `maxp` stack plus
256 entries (at most 16 384); per snapshot 2 000 000 instructions. Any failure draws that glyph unhinted.

### Glyph mask cache

The mask cache (`GlyphMaskCache`) groups masks in strikes (face, transformation, bold, mode, hinting, outline size).
Text looks its strike up once per run of glyphs, under the lock of the strike's shard, and then each glyph without a
lock: a strike is an open-addressing table of mask references, and a cached mask is its own entry (its key, reference
flag and clock links are fields of `GlyphMask`). Writers (adding, evicting, the idle sweep) hold the shard lock and
publish slots and rebuilt tables with volatile writes; a reader that races with them finds the mask, or misses and
builds it, and `Add` returns the mask cached meanwhile. A mask evicted while a reader holds it stays valid (masks are
immutable once built). Marking a mask used (the CLOCK reference flag and the coarse idle stamp) is a plain write;
a lost write only makes the mask a little more likely to be evicted. Hit and miss statistics are counted per text
run and kept per thread, so drawing text writes no shared counter. The byte cap (32 MB by default) is global; a shard
over it evicts from its own masks.

### 11-13. Font index and font caches

- `FontCollectionIndex.FindFamily` built the name maps under the lock, released it, locked again and dereferenced
  `byFamily!`: a concurrent `Add` (a `PrivateFontCollection` shared by the application and filled while other threads
  look up fonts) set the maps to null in between, and the lookup threw `NullReferenceException`. The maps are now an
  immutable snapshot (`NameMaps`) built under the lock and published through a volatile field; lookups never lock and
  return shared read-only arrays instead of a new list per call.
- `InstalledFonts.LayoutFaces` was a `ConcurrentDictionary` keyed by `OpenTypeFace`: every face of every private font
  collection ever used stayed reachable (with its file bytes). It is now a `ConditionalWeakTable` (the entry lives as
  long as the face), with a 4-slot array per face filled by compare-exchange.
- The fallback-chain cache key included the primary face id and was a new string per call. It is now a struct key
  (face id plus up to 16 scripts packed in two words) and the cache is cleared when it reaches 1024 chains per style.

### 14, 15. Lazily parsed font tables

`OpenTypeFace` shares one parsed face between all threads. `Kern`, `Gpos`, `Gsub` and `Fvar` set the table field and
then a `bool` "loaded" flag. On weak memory models (ARM64) a reader could see the flag before the field and take a
font with kerning for one without. The flags are now written with `Volatile.Write` and read with `Volatile.Read`. The
other lazy fields store complete objects with `??=` or `Interlocked.CompareExchange` (safe: object publication has
release semantics in .NET, and recomputing gives an equal result).

### 16. `Pen.DashPattern` aliasing (also in released 4.2)

`DashStyle = Dash` stored the static `Dash` array in the pen and `DashPattern` returned it, so
`pen.DashPattern[0] = 10` changed the dash pattern of every pen of the process (all threads, all requests) with that
style. The setter also kept the caller's array. GDI+ copies in both directions; SDM now does too. The stress runner
checks a fresh dashed pen in every draw operation.

### 17. `TextureBrush` clones

`TextureBrush.Clone()` shared the `TextureDescription`, and `GetPaint` writes the brush's wrap mode and transform into
that description before creating the paint. A clone configured differently and used on another thread changed the
original's description between those writes and the paint creation: wrong tiling, intermittently. Clones now copy the
description and share only the read-only texels.

### 18. Stock objects

`Brushes.*`, `Pens.*` return a new immutable object per access (modification throws `ArgumentException`), so they are
thread-safe by construction and one request cannot change them for another. GDI+ (System.Drawing.Common) caches
`Brushes.*` per thread and lets callers change them (corpus golden `brushes/solid-props`: `system-brush-modify` does
not throw, and the change is visible afterwards on that thread): in a thread-pool server that leaks a change from one
request to all later requests on the thread, so SDM keeps throwing (decision for the coordinator: parity or safety;
safety is kept). New here: stock brushes and pens (and the brush and matrix of a stock pen) suppress their finalizers,
which hold no resource; this keeps `Brushes.Red`-style code from filling the finalization queue and promoting garbage.
`SystemBrushes`/`SystemPens` return mutable objects (GDI+ makes them immutable; unrelated to threading, not changed).

### 19, 20. Switches and static defaults

`AppContext.TryGetSwitch` locks a process-wide dictionary; it was called on every typographic `DrawString`. It is now
read once, like the other switches. `Graphics.DefaultStrictPixelOffset` is a public process-wide setting (atomic
`bool`); set it at startup.

### 33. JPEG files decoded on first use

A `Bitmap`/`Image` loaded from a JPEG keeps its own copy of the file and the header facts (size, pixel format,
resolution, property items) and decodes the pixels on first access. `CurrentRaster` decodes under the image lock and
publishes the raster with `Volatile.Write`; the reduced raster is dropped (not pooled: a concurrent reduced draw may
still sample it) and the image gives up its share of the file (pooled bytes go back when no clone shares them, #37). `GetReducedRaster` (used by `DrawImage` for reductions of 8x and more with
high-quality filters) decodes under the same lock and keeps the last reduced raster, published with `Volatile`; a
reduced raster is only read. `Clone()` of a pending image shares the immutable file. `Dispose(true)` pools the
reduced raster like the full one (same rule: the caller must not dispose an image another thread is drawing).

### 37. ImageAnimator

`ImageAnimator` (System.Drawing.Common API) keeps a table of animated images under one lock. A single
`System.Threading.Timer` (thread pool, no thread of its own, created with execution-context flow suppressed) is
created by the first `Animate` and disposed when the table becomes empty; each tick advances the frame clocks of
the due images and reschedules the timer for the next due frame (at least 10 ms ahead, at most 1 s so disposed images
are found). The timer never touches an image: it marks the frame as pending and raises the handlers (sender = the
image) outside the lock, each delegate of a multicast handler separately, catching exceptions so a failing handler
can neither terminate the process (thread-pool callback) nor starve the other handlers. `UpdateFrames(image)` and
`UpdateFrames()` call `SelectActiveFrame` on the caller's thread, under a per-image lock (two threads updating the same
image do not interleave). `UpdateFrames()` follows the documentation ("all images currently being animated"), so in a
server it also changes images of other requests: that is safe because `SelectActiveFrame` swaps the raster reference
under the image lock and never recycles the previous frame's memory (a thread still drawing the image reads a
complete frame), but `UpdateFrames(image)` is the better call for server code. Memory: an image is referenced from
`Animate` until its last handler is removed, its loop count is played out (the last frame shown), or it is disposed
(dropped at the next tick); a server that forgets `StopAnimate` on a disposed image therefore leaks nothing. Delays
under 20 ms play as 100 ms; loop count 0 or absent loops forever. net48 forwards to the GDI+ `ImageAnimator`.

### 38. Animated GIF memory policy

A GIF is parsed once (block structure, no decompression) and its frames are decoded lazily by
`SelectActiveFrame`, composited in order on a 32bpp canvas: requesting the next frame costs one frame decode, going
back restarts from frame 0. The image keeps the file bytes, the active frame (W × H × 4, owned by the image, dropped by
the GC when another frame is selected because a concurrent reader may still use it), the composition canvas
(W × H × 4) and, only when some frame uses disposal 3, a saved canvas: at most 3 × W × H × 4 bytes plus the file,
whatever the frame count (a 500-frame 400 × 300 GIF holds about 1.4 MB of pixels, not 240 MB). LZW index buffers are
scratch from `LargeArrayPool` (returned after each frame). Limits (untrusted files): the canvas and every image
against `CodecLimits` (MaxPixels, MaxDimension, 10 000 frames), one composited frame against MaxTotalBytes, and the
compositing work of one `SelectActiveFrame` (canvas pixels × frames ≤ 2^32); the LZW output of an image is bounded by
its compressed size (4096 indices per code) and by the canvas rows it can reach.

### 25-30. Checked and safe

- `Image.CurrentRaster` creates the raster under the image lock; `AttachGraphics`/`DetachGraphics` are locked, also
  when a leaked `Graphics` is finalized on the finalizer thread.
- No finalizer returns memory to a pool: only `Dispose(true)` releases a raster, and only when no `Graphics` draws into
  it and it is not locked; buffers over caller memory are never pooled.
- Metafile playback state is per playback; the dash and symbol tables are static read-only arrays.
- The SVG model is not modified during rendering (warnings go to a per-render list), so one `SvgDocument` can be
  rendered by several threads at once.

### 42. SVG renderer memory

Measured first (`samples/svg/4-stress.svg`, 800 × 600, 9 700 elements; EventPipe allocation ticks with stacks, a
heap walk with forced collections while one render runs, and `GC.GetGCMemoryInfo` during 16 parallel load + render
operations):

- **One render allocated 52 MB**: shape geometry built per element and per render, twice for the content of a
  masked, clipped or semi-transparent group (once to measure the layer, once to paint), in growing `List`s
  (`Vector2[]`, `SvgPathCommand[]`, `SvgPath`: 31%); `GraphicsPath` copies of every path (`PointF[]`, `byte[]`: 16%);
  a `Pen` (with its own `SolidBrush` and `Matrix`), a `SolidBrush` and two `Matrix` per element (all finalizable);
  the gradient's href chain and stops resolved again for every shape it paints; closures per element; one
  full-size float copy of the mask content that was never given back to the pool (7.7 MB per render); clip and mask
  coverage arrays (1.9 MB each). One load allocated 18 MB (two `Dictionary<string, string>` per element, the input
  copied through a doubling `MemoryStream`) and the document kept 8.9 MB.
- **Under 16 parallel load + render operations the large-object heap dominated**: it grew to 550 MB between Gen2
  collections, mostly full-size float filter buffers (three per feTurbulence + feColorMatrix run, 23 MB, more than the
  64 MB SVG pool can hold for 16 renders), the loader's input copies and layer bitmaps; every Gen0 collection also
  promoted the documents and geometry of the renders in flight.

What changed (output bit-identical; the W3C, sample and feature renders hash the same before and after):

| Change | Where |
|---|---|
| Shapes are built into **scratch paths of the render** (a stack: shapes nest through markers, patterns, masks and clip paths), reused by every shape and dropped with the render; `SvgPath` keeps arrays sized by the builders, not lists | `RenderContext.BuildShape/RentPath`, `SvgShapeBuilder`, `SvgGeometryParser`, `SvgPath` |
| Fills and strokes go **straight to the engine**: path points into a reused `PathGeometry`, a reused `SolidBrush`, a reused `PenDescription` filled as `Pen.FillDescription` fills it, the world transform set as elements (`Graphics.TryStrokeGeometry`, new; declines on metafile recording, which gets a real `Pen`) | `EngineDrawing`, `RenderSurface.SetTransform`, `Graphics.FillCore.cs` |
| The **paint-server answer** (solid colour / paints nothing / needs a shader) is kept on the server element | `SvgPaintServer.TryGetSolidColor`, `SvgElement.PaintServerInfo` |
| Mask luminance from the 8-bit layer (no float copy); clip and mask coverage from the SVG pool | `SvgLayer.ApplyLuminance`, `ClipMaskBuilder` |
| Filters: the output buffer only when the result is converted; feColorMatrix in place when it is the last reader of its input; blur integer planes from `LargeArrayPool<int>` | `SvgFilterRun`, `SvgArrays` |
| Loader: the input read into a pooled array sized from the stream; compact attribute / specified-property maps; child lists created with the first child | `SvgXmlLoader`, `SvgAttributeMap`, `SvgElement` |
| Engine: `Stroker.Stroke` allocated its empty result on every call | `Stroker.cs` |

**Why no geometry cache on the document.** Caching each element's built geometry on the document was considered (not
built): it would save the second build of measured groups and the rebuilds of repeated renders, but it would keep the
geometry of every element alive as long as the document (estimated from the path sizes at about 2.5 MB for 4-stress,
some 40% of its document) and promote it into Gen2 under load, which is what the server peak is made of; the scratch paths remove the same allocations without keeping
anything. What is kept on the document is only the paint-server answer: one small immutable record per gradient or
pattern element, a pure function of the document. The document cannot change after loading (the public API has no
mutation; the loader's own mutations clear the record), so there is nothing to invalidate; renders on several threads
publish the record with a volatile store and at worst compute it twice.

**Thread safety.** Everything else is per render: the render context (one thread) owns the scratch paths, the engine
drawing state and the warning delegate; pooled arrays are exact-length rentals that are fully written (coverage,
luminance, blur planes) or cleared (filter buffers) before they are read and given back once. Tests:
`SvgRenderConcurrencyTests` (every sample and a feature document with masks, nested clip paths, a pattern, markers,
dashes, non-scaling strokes, filter chains and text, at three transforms: 16 threads sharing one document, 16 threads
loading their own, and both at once on different documents, all equal to the single-threaded pixels; making the
scratch-path stack static fails 9 of the 12), the stress runner's `svg-shared-all` workload, `SvgAttributeMapTests`.

Measured after (same machine, load 3-8 from other jobs; MB = 2^20 bytes):

| `4-stress.svg` | before | after |
|---|---:|---:|
| Allocated per render (warm, one thread) | 52.4 MB | 8.8 MB |
| Allocated per load | 18.1 MB | 11.1 MB |
| Loaded document | 8.9 MB | 6.3 MB |
| Memory suite SvgRender, peak working set × 1 / × 4 / × 16, workstation GC | 276 / 564 / 1172 | 151 / 298 / 673 |
| Same, server GC | 310 / 910 / 1567 | 155 / 316 / 866 |
| Managed allocations per operation (load + render) | 72-74 MB | 23-24 MB |

The other samples: 1-poster 14.4 → 1.7 MB per render, 2-mandala 7.7 → 4.0 MB, 3-dashboard 7.3 → 2.6 MB.

Time (one thread, warm, `SvgRender bench`, median of 25 runs, two rounds, load average below 2.5): 4-stress render
129 → 99 ms and load 16-17 → 12 ms; 1-poster render 25-28 → 23 ms; 2-mandala 18 → 16.5-17 ms; 3-dashboard 19-22 →
20-23 ms (the same within noise; minimum 18.5-20.1 → 18.9-20.3 ms). Benchmark suite ComplexVector (4-stress):
124 → 113 ms and 64 → 19 MB allocated per operation (an earlier pair of runs: 117 → 99 ms).

## Stress tests

- `tests/System.Drawing.Concurrency.Tests` (xUnit, `dotnet test`): every workload on 8-12 threads compared with its
  single-threaded hash; new bitmaps never contain pixels of disposed ones (also across threads); write-only LockBits
  copies are cleared; pool budget, double return, trimming; stock objects, dash patterns, texture brush clones, shared
  `FontFamily`/`Font`, font index under concurrent adds, sharded glyph cache, nested parallel loops, shared
  `SvgDocument` and shared `Bitmap` sources; the `hinted` workload (grid-fitted text in the four grid-fit hints).
- `tests/System.Drawing.Concurrency.Stress` (console): for 1, 4, 16, 64 threads, a mix of server workloads on separate
  objects plus shared readers (draw shapes, gradients, texture/hatch brushes, dashed pens, text in several scripts
  with fallback, DrawImage; PNG/JPEG/GIF round trip; SVG load and render, also of a shared document; WMF/EMF/EMF+
  playback; MeasureString loops; grid-fitted (hinted) text and MeasureCharacterRanges in the four grid-fit hints;
  complex-script shaping; load-resize-save of a JPEG; 1024 × 768 bitmaps through the pool; thumbnails of JPEGs
  decoded on first use: own bitmaps, a shared bitmap that only ever gets reduced decodes at two scales, clones of it
  decoded at full size; `GetThumbnailImage` of a JPEG with an EXIF thumbnail, own and shared bitmaps, which use the
  embedded thumbnail and are never decoded; an animated GIF written with `SaveAdd`, its frames selected forward and
  backward, saved again, or played with `ImageAnimator`). Every result is
  compared with the single-threaded reference hash. Reports errors, mismatches, ops/s and scaling, memory after full
  GC at the start, middle and end of each phase, allocations per op, GC counts and pause time, lock contention, then
  runs the data-leak check, then the idle-release check (pooled bytes over `--idle` seconds, no induced collection).
  `dotnet run -c Release -- --threads 1,4,16,64 --duration 20 --json result.json`.

## Measured results (4-core VM shared with other jobs; load average 3-20 during the runs, so throughput is noisy)

Stress runner, 20 s per thread count, server GC (`DOTNET_gcServer=1`), `DOTNET_GCHeapHardLimit=2 GB`, all eight
workloads mixed, every result checked against the single-threaded hash:

| Threads | ops/s | Scaling | Errors | Mismatches | Alloc/op | GC pause | Lock contentions | Heap after full GC (start / middle / end of phase) |
|---|---|---|---|---|---|---|---|---|
| 1 | 86.4 | 1.00 | 0 | 0 | 2.98 MB | 3.9% | 10 | 104 / 104 / 102 MB |
| 4 | 203.1 | 2.35 | 0 | 0 | 3.14 MB | 7.0% | 5 | 132 / 142 / 121 MB |
| 16 | 186.0 | 2.15 | 0 | 0 | 3.23 MB | 9.9% | 34 | 214 / 252 / 137 MB |
| 64 | 136.9 | 1.58 | 0 | 0 | 3.57 MB | 16.9% | 320 | 514 / 498 / 117 MB |

Leak check (64 threads, 10 s): 9 699 new bitmaps of 6 sizes (85 KB to 3 MB, five pixel formats) checked while
63 951 bitmaps filled with a secret pattern were disposed: 0 non-zero pixels, 0 non-zero write-only LockBits copies.
Heap after full GC: 103 MB at start, 84 MB at the end, 74 MB after 15 s idle (pools trimmed to 0); the working set
stays at the high-water mark of the 64-thread phase (the GC keeps freed regions committed).

Steady state, 16 threads for 100 s (workstation GC, 6 samples): heap after full GC 229, 230, 222, 250, 239, 213,
241 MB while running, 109 MB when the threads stopped, 74 MB after idling; working set 611-914 MB, 608 MB idle.
Flat: no growth over time. The live heap under load is the working data of 16 concurrent renders (the SVG
workload alone allocates about 20 MB per operation in the SVG renderer's own objects: paths, styles, layers).

Scaling is limited on this machine by the CPU shared with other jobs and by the GC (the SVG and resize workloads
allocate most of the bytes); the same runner on the base commit (7b155f5), same conditions: 67.8 / 146.5 / 152.1 /
83.8 ops/s for 1 / 4 / 16 / 64 threads, heap 715 MB in the middle of the 64-thread phase (498 MB now), 124 MB at
the end (84 MB now), 1104 MB idle working set (779 MB now). The base commit fails the dash-pattern check of the
draw workload immediately (finding 16).

Single-thread cost of the changes (alternating runs, 1 thread, 15 s each, ms per operation, base → new):
draw 1.34-1.48 → 1.41-1.43, codec 1.39-1.50 → 1.42-1.45, svg 35.7-39.3 → 37.6-38.3, metafile 0.79-1.11 →
0.81-0.83, measure 0.63-0.72 → 0.65-0.67, resize 37.8-43.2 → 39.8-40.7 (before the JPEG plane pooling; after it
1.5 → 0.39 MB allocated and 30 → 2 Gen2 collections per 4 s), large 2.16-2.34 → 2.20-2.54: within the noise.
Engine benchmarks (Geometry, Raster, Font, Codec): unchanged within the noise; the stroker still allocates 348 KB per
10 000-segment stroke (a first version that dropped large per-thread buffers allocated 2.2 MB; hence the shared
slots). The full GDI+ corpus (1112 cases) renders identically before and after (`DrawingCorpus sbs`: 0 differences).
