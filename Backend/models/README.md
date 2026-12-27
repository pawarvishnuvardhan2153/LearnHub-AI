# Local embedding model assets

The ONNX model and tokenizer are not committed. Run `scripts/get-embedding-model.ps1` from the repository root to download the pinned public model revision and verify its SHA-256 checksums.

Required files:

- `models/all-MiniLM-L6-v2/model.onnx`
- `models/all-MiniLM-L6-v2/tokenizer.json`

The model is `sentence-transformers/all-MiniLM-L6-v2`, revision `1110a243fdf4706b3f48f1d95db1a4f5529b4d41`, licensed under Apache-2.0. The Dockerfile acquires the same immutable revision and verifies hashes during image builds. Keep the model binaries out of Git.
