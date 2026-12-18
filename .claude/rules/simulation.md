---
paths:
  - "Assets/_Afterfall/Scripts/Core/**"
  - "Assets/_Afterfall/Scripts/Domain/**"
  - "Assets/_Afterfall/Scripts/Persistence/**"
  - "Assets/_Afterfall/Scripts/Services/**"
---

# Simulation layers

- C# 9, netstandard2.1, no `UnityEngine`, no new packages. These files also compile in `tools/dotnet/AfterfallSim`.
- Core depends on nothing; Domain on Core; Persistence on Domain and Core; Services on all three.
- Mutations return `OpResult`; player-facing outcomes are published as `Notification` events.
- Randomness comes from a saved `DeterministicRandom` stream on `WorldState`, never `System.Random` or time.
- A new field on a save DTO must have a default that means "not present" so older saves load; add it to
  both directions of `WorldStateMapper` and cover it with a save and load test.
- Content JSON is loaded with unknown fields as errors: add the property to the definition class before
  using a new field in data, and a check to `ContentValidator`.
