# AOT and transport probes

`check-transport-matrix.ps1` parses the `## Transport and store matrix` table in
`docs/guides/aot.md`. Every `src/Jeninnet.CQRS.Transport.*` project and the in-memory transport
must have an owned row with one of these statuses:

- `Certified` — a native AOT publish and run is clean.
- `Trim-clean` — `PublishTrimmed` is clean; native AOT is not claimed for that provider.
- `Documented exception` — the probe emits known trim/AOT warnings; the row names the owner and
  evidence command.
- `Outside claim` — the provider or store is deliberately outside the AOT claim.

```powershell
pwsh ./scripts/aot/check-transport-matrix.ps1 -RequireCertified INMEMORY,HTTP,NATS
```

`publish-transport-probe.ps1` publishes one transport from
`samples/Jeninnet.CQRS.Sample.AotTransportProbe`. Omit `-Aot` for trim analysis; add `-Aot -Run`
for a native publish and execution. Use `-AllowWarnings` only for a documented matrix exception.

```powershell
pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport HTTP -Aot -Run
pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport KAFKA
pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport RABBITMQ -AllowWarnings
```

The probe never connects to a broker. These commands prove the client graph, not the AOT support
of a vendor service or the availability of a remote endpoint.
