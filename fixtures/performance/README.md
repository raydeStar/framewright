# Performance test vectors

`hall-010.performance-test.json` is the HALL-010 test vector from
`docs/goals/directed-performance.md` (section 3), copied verbatim. It is a test
envelope, not a product format: Framewright, the Reference Asset Compiler and
ComfyUI cannot import it.

Intervals are half-open, in frames at the stated rate. Tests build the neutral
creative input from `case`, `rate`, `frames`, `beats`, `events`, `contacts`,
`locked` and `flexible`. `profileExpectations` and `replayProbe` stay in the test
harness and must never reach that input: changing a price, a destination or a
replay rate leaves the frozen creative input, and its digest, unchanged.

Used by the P00 offline baseline:

- `tests/StoryboardStudio.Api.Tests/DirectedPerformanceP00VideoTests.cs`
- `tests/StoryboardStudio.Api.Tests/DirectedPerformanceP00GameplaySimulationTests.cs`
