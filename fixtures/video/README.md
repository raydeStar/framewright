# Video packet fixtures

`hall-010-follow-packet-v4.json` is the `followBlockout` section of a version 4
H3 follow-motion packet for HALL-010, as the packet writer froze it at V01
(commit 88f3a89) and V01a left it. Local ids are replaced by `id-N` in order of
first appearance; hashes, frame counts, tags and words are as written.

`DirectedPerformanceV01aGuideExchangeTests` prepares the same packet through the
production path and compares it with this file, so a change to what H3 is given
for an existing shot shows up as a failing test, not as a silent new packet
shape. A deliberate new packet shape belongs in a new packet version with its own
fixture; this one stays as the record of version 4.
