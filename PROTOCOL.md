# Bluetooth protocol and Windows behavior

The original 8BitDo Ultimate 2.4G on firmware 2.04 uses classic Bluetooth HID service `1124`, vendor `2DC8`, product `3012`. USB can share the product ID. Match the transport as well.

## Input

Offsets count from zero and include the report ID. The reader expects exactly 11 bytes.

| Offset | Field |
| --- | --- |
| 0 | Report ID `03` |
| 1 | Low nibble hat, clockwise from north, 15 centered |
| 2–5 | Left X/Y and right X/Y, center 127. Y is inverted for Xbox |
| 6–7 | Right then left analog trigger |
| 8–9 | 16 button bits, little endian |
| 10 | Battery Strength, usage page 06 usage 20, 0–100 |

The display uses a rolling median of up to five valid samples. The controller state comparison excludes battery data. A battery update alone never generates an Xbox button or stick event.

## Output

The stock SDP record advertises `05` as the output report ID and four data bytes. Windows can accept a five-byte write that produces no vibration. On the tested adapter the actual four-byte packet was rejected with Windows error 87 until the cached descriptor was corrected and the radio physically reconnected.

| Byte | Meaning |
| --- | --- |
| 0 | `A5` report ID |
| 1 | `DB` constant |
| 2 | Large, low-frequency motor, 0–255 |
| 3 | Small, high-frequency motor, 0–255 |

Stop both motors with `A5 DB 00 00`. Do not prepend `05` or the Bluetooth transport header. See the [original model-specific observations](https://github.com/pabragin/moonlight-tcl/pull/5).

The offline tool checks a known 372-byte SDP layout for the HID service in `CachedServices` and `DynamicCachedServices`. Only the output item ID and report count change. All input items remain intact. After reconnecting, BatteryPad checks the active Windows HID capabilities before opening a separate output handle. Xbox feedback is coalesced on a worker so a slow write cannot block stick processing. The worker attempts a zero report on exit and after eight seconds without renewed feedback. Long effects without refresh can therefore end early.

## Timing

The `--timing` command measures host-observed gaps, including Bluetooth scheduling and time spent waiting for CPU. State changes count distinct consecutive mapped input states. A held button can legitimately result in no changes. No individual button values or addresses are logged. Verify game frame times separately.
