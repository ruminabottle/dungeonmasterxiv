# dungeonmasterxiv
Dalamud Plugin for tracking rolls, initiative, and all that.

Sessions pass through a relay. **[Relay service policy](RELAY-SERVICE-POLICY.md)** — what it stores,
what it can see, what is kept and for how long, and what happens if it goes away.

## Credits

**Included in the plugin**

- **[Teamcraft](https://github.com/ffxiv-teamcraft/ffxiv-teamcraft)** (MIT): the data behind the monster
  list, which says which names go with which monsters. We ship a trimmed copy.
  [Licence](Data/Monsters/Teamcraft-LICENSE.txt)
- **[Bouncy Castle](https://github.com/bcgit/bc-csharp)** (MIT): cryptography.
  [Licence](Data/Licenses/BouncyCastle-LICENSE.txt)
- **[Cinzel](https://github.com/NDISCOVER/Cinzel)** by Natanael Gama (SIL Open Font License 1.1).
  [Licence](Data/Fonts/Cinzel-OFL.txt)
- **[Spectral](https://github.com/productiontype/Spectral)** by Production Type (SIL Open Font License 1.1).
  [Licence](Data/Fonts/Spectral-OFL.txt)

**Built on**

- **[Dalamud](https://github.com/goatcorp/Dalamud)**, the plugin framework, with
  **[FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs)** and
  **[Lumina](https://github.com/NotAdam/Lumina)**, which it provides.

**Learned from**

These plugins showed that NPCs could be placed in the world, and what to watch out for. None of their code
is used here.

- **[MasterEvent](https://github.com/Ashfall-Codex/MasterEvent)**, which also shares a DM's NPCs with players
- **[Brio](https://github.com/Etheirys/Brio)**
- **[A Realm Repopulated](https://github.com/NetStyx/ARealmRepopulated)**
- **[RaidsRewritten](https://github.com/Ricimon/FFXIV-RaidsRewritten)**

FINAL FANTASY XIV is a registered trademark of Square Enix Holdings Co., Ltd. This project is not affiliated
with or endorsed by Square Enix.
