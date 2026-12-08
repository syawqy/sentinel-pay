using Xunit;

namespace SentinelPay.IntegrationTests.Infrastructure;

/// <summary>
/// The four scenario classes share one Testcontainers database — and each test registers
/// webhook endpoints that stay active for the whole run, so every payment fans out across
/// all of them. Running the classes in parallel multiplies app instances, outbox workers
/// and circuit-breaker noise against the same rows, which can starve a message's delivery
/// past its assertion window. Serializing the collection keeps each scenario's delivery
/// timing deterministic; unit and E2E collections still run in parallel with it.
/// </summary>
[CollectionDefinition("Scenarios", DisableParallelization = true)]
public sealed class ScenarioCollection;