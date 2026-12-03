# Leosac Credential Provisioning Encoding Worker Contracts

Shared contracts for integrating with the [Card Encoding Worker](https://github.com/leosac/card-encoding-worker).

The package provides interfaces in `Leosac.CredentialProvisioning.Encoding.Worker.Contracts`:

- `IReaderHub`: API version and credential encoding operations exposed by the worker's SignalR reader hub.
- `IReaderClient`: remote reader and card operations invoked by the worker.
- `IProductionNotification`: encoding error and process completion notifications.

The worker exposes the SignalR hub at `/reader`. See the [project documentation](https://github.com/leosac/card-encoding-worker#readme) for installation, configuration, and API access.

The package targets .NET 8, .NET 10, and .NET Framework 4.8 and is licensed under AGPL-3.0-only.
