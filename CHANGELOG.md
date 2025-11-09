# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Core SharpQLite library infrastructure
- Test framework and utilities
- Integration tests for binary compatibility
- Compatibility tests against C reference implementation
- Performance benchmarks using BenchmarkDotNet
- Memory leak detection tests
- Binary compatibility verification tests
- Build system with multi-targeting support
- Command-line interface (CLI) foundation

### Changed
- Improved build infrastructure in Directory.Build.props and Directory.Build.targets

### Fixed
- Build configuration consistency

## [0.1.0] - 2025-11-09

### Added
- Initial project setup
- Project structure for C# translation of SQLite 3.51.0
- Reference SQLite source code (version 3.51.0) in sqlite-src-3510000/
- Core utility tools (Replace.cs, GetFile.cs)
- Comprehensive documentation of translation strategy
- Test data and fixtures directory
- GitHub Actions CI/CD workflow
- Example programs and scripts

[Unreleased]: https://github.com/jas88/SharpQLite/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/jas88/SharpQLite/releases/tag/v0.1.0
