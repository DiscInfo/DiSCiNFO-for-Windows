# Numerical and production replay

These optional checks compare the shipping C# detector with saved numerical
prototype measurements. They do not download media. Supply your own measurement
folder (`<id>/result.json` and numbered `.npz` profiles) and local disc paths.

```
python export.py /path/to/measurements /tmp/aspect-replay.bin
dotnet run --project AspectReplay.csproj -- /tmp/aspect-replay.bin
```

The exporter requires numpy. The runner asserts every sample's paired boundaries
and every title's crop, ratio and joint support, including unknown results.

`RealDiscs.csproj` exercises the actual `VisibleAspectRatio.Measure` entry point,
including its planner, file reads, native helper, field recovery and aggregation.
Build it, place the shipped `ffmpeg/` directory next to `RealDiscs.dll`, then run:

```
dotnet RealDiscs.dll /path/to/private-plan.json /path/to/measurements
```

The private plan is a JSON array with `disc`, `dvd`, `playlist` and
`samples: [{"path": "/local/disc/VIDEO_TS/VTS_01_1.VOB", ...}]` entries. Only DVDs
are re-read. Local paths and media are not part of this repository.

For bounded, encoded synthetic fixtures, the first runner also accepts:

```
dotnet AspectReplay.dll native /path/to/frame_decode /path/to/fixtures.tsv
```

Each TSV row contains a local MPEG chunk path, left, right, top and bottom edge.
Use -1 for an unknown axis, or -2 for all four edges when no eligible pictures
are expected. The checks run the C# protocol reader, quality gate and paired
sampling, not just the native helper in isolation.
