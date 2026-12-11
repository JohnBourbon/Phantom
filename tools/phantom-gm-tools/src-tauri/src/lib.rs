//! Library half of Phantom GM Tools.
//!
//! The certificate-bundle logic lives here (instead of only in the `phantom-gm-tools` binary) so it
//! can be unit-tested: the binary carries a Windows manifest that asks for elevation, and an
//! elevated test harness cannot be launched by `cargo test`.

pub mod cert_bundle;
