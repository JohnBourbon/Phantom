//! Library half of Phantom GM Tools.
//!
//! The binary carries a Windows manifest that asks for elevation. Keep logic that can run
//! without elevation in the library so it can be unit-tested with `cargo test --lib`.

pub mod cert_bundle;
pub mod update_source;
