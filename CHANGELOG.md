# Leosac Credential Provisioning Encoding Worker - Changelog
## Unreleased
### Added
- HSM token chosen by its label (`PKCS11TokenLabel`, `--pkcs11-token-label`) or slot (`PKCS11Slot`), and `GET /hsm` reporting whether the token is found and the PIN accepted, checked in a child process so that the PKCS#11 library of the encoder is never touched. New dependency: Pkcs11Interop (Apache-2.0)
- Provisioning from Leosac Credential Provisioning Server (`Options:Provisioning`): templates and keys from the team's signed bundle, pulled with the worker's provisioning token or read from a downloaded file, `POST /provisioning/sync` and `GET /provisioning`. Needs Leosac.CredentialProvisioning.Worker 1.26.0 and the Leosac.CredentialProvisioning packages 1.30.0
- Helm chart `charts/cps-encoding-worker` for a worker provisioned by its bundle (values given by the server's *Run it yourself* panel)
- Each encoding process works with the keys loaded when it starts: keys changed meanwhile (key sync, provisioning bundle) apply to the next process, never halfway through a card

## v1.27.2
### Changed
- Update dependencies

## v1.26.0
### Changed
- Add CORS

## v1.25.0
### Changed
- Add variants and parameterized properties support

## v1.24.0
### Changed
- Upgrade from .NET 8.0 to .NET 10.0

## v1.23.0
### Changed
- Fix MAC calculation on DESFire chained command over a SAM AV2 host secure channel

## v1.22.1
### Changed
- Fix template data alignment when using Morpho CFV format

## v1.22.0
### Changed
- Add CheckFieldValueMaxLength property on access control service
- Skip NFCApplicationKey parameter on WriteSDMFile action if KeyId is empty

## v1.21.0
### Changed
- Add optional NFCApplicationKey property on WriteSDMFile
- Fix potential segfault on InitializeKeySet DESFire command

## v1.20.0
### Changed
- Remove unnecessary key authentication on Write SDM helper command
- Fix SSCPv2 reader communication

## v1.19.2
### Changed
- Fix wrong MAC calculation on DESFire EV1 full communication mode response

## v1.19.0
### Added
- Support for STid Biometric readers on Prepare Biometric Data Service

### Changed
- DESFire EV1 legacy random UID detection on cardprobe
- Global option to use system readers (for PC/SC only atm)
- Avoid default use of DESFire ISO Authenticate command
- Fix reference to SAM chip and check for old key declaration on DESFire change key

## v1.18.1
### Added
- Options to configure a global PKCS#11 library
- Handle SAM Authenticate Host option
- New parameter to force the SAM type

## v1.17.0
### Added
- NDEF related commands and service
- FromField property on NdefRecord
- DESFire EV2 NXP ECDSA Originality Check
- DESFire EV3 options for SDM