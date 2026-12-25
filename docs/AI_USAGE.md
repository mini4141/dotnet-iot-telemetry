# How AI tools were used

An AI coding agent (Claude Code) wrote most of the code, tests, infrastructure and documents in this repository from the rules in `CLAUDE.md` and the specification in `SPECS.md`.

What keeps that output honest:

- The central claim is measured, not stated: the drill kills the processor and compares three counts that come from different places, the devices, MongoDB and PostgreSQL.
- The integration test uses a real Kafka, MongoDB and PostgreSQL and delivers every reading twice.
- The databases enforce the rules themselves: one document per device and sequence number, one open alert per device.
- Compiler warnings, known vulnerable packages, formatting and lint findings fail the build.
- CI repeats every layer that does not need the cloud, including the drill.
