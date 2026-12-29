# Regression checks

Run `sh tools/test.sh` from the repository root. Docker builds the checks using
.NET 10, then runs them without network access as an unprivileged user. A failed
assertion exits with code 1. `tools/build.sh` runs these checks before packaging.

With a local .NET 10 SDK, use:

```sh
dotnet run --project tests/RegressionTests/RegressionTests.csproj -c Release
```

The unreadable-file check is skipped when run as root or outside Linux; the Docker
command exercises it. The tests generate and delete small temporary fixtures.

Coverage includes complete and truncated DVD data, missing VOBs, partial sectors,
read failures after metadata discovery, scan cancellation, CLI exit status,
ISO9660-only image diagnostics, subtitle formatting and scan-state handling,
PAL/NTSC selection, version lines, and DVD/BD aspect-ratio aggregation and resampling
decisions. `RegressionTests/aspect-cases.tsv` contains synthetic crop measurements
with independent geometric expectations. It is intentionally labelled synthetic.

The DVD fixtures contain minimal IFO metadata and zero-filled VOB sectors. They
exercise metadata and error handling, not DVD authoring conformance or video
decoding. Blu-ray formatting checks use the report data model; they are not an
end-to-end Blu-ray parser test. Aspect checks exercise production aggregation via
reflection so the private sampling types do not become public test APIs.

`LinuxHarness` remains the diagnostic tool for inspecting actual discs. Its output
alone is not a regression test.

## Real-disc reports

`real-disc-cases.json` records two short titles compared with the released 1.2.5
binary and the 1.2.6 candidate. The numerical measurements agreed; expected report
format changes are reflected in the fixtures. These are regression baselines,
not an independent validation of aspect-ratio accuracy. They identify particular
copies by their disc sizes and title/playlist selection; other editions may differ.
Neither media nor machine-specific paths are stored in the repository.

Set `DISCINFO_TEST_AIRBORNE_DVD` and `DISCINFO_TEST_CLIFFHANGER_BD` to your matching
disc folders, then run:

```sh
python3 tests/verify-reports.py --discinfo /path/to/discinfo --require-all
```

This checks the entire quick summary except its machine-dependent disc label,
including repeated audio/subtitle fields, and rejects scan errors or warnings.
Missing inputs are explicitly skipped; `--require-all` turns any skip into a
failure. A run with no executed cases always fails. Supply `--cases file.json`
for additional DVDs or Blu-rays in the same format. Do not silently regenerate
expectations from a new build when a comparison fails.

The contributor's 35-title reference measurements and prototype are still needed
to evaluate the proposed replacement aspect detector.
