# DeepFilterNet

Noise filter by Hendrik Schröter, dual-licensed MIT / Apache-2.0 (see the license files).

Source: https://github.com/Rikorose/DeepFilterNet, commit `7b14b895fe7fc42cab72b4a4c1e49c982bd6404b`, with the `Cargo.lock` kept here.
Built with Rust stable (`x86_64-pc-windows-gnu`) and w64devkit 2.12.1:

    cargo rustc --release --lib -p deep_filter --no-default-features --features capi --crate-type cdylib

w64devkit has no `libgcc_eh.a`; an empty one on the library path is enough.
