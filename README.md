# Ashen Dominion – Gameplay Systems Showcase

Ashen Dominion is a dark-fantasy RTS I'm building solo in Unity (C#).
Light is the core resource, and combat is built around unit control, micro and counters.

This repo contains the gameplay scripts from the project. The full Unity project is private while in development.

## Start here
- `Economy/ResourceManager.cs` – the resource economy
- `Economy/EmberFallManager.cs` – contested embers falling across the map
- `AI/FactionAI.cs` – shared AI base that each faction builds on
- `Combat/UnitAbility.cs` – base for all unit abilities
- `World/MapGenerator.cs` – map generation

## Systems

**Economy** (`Economy/`)
Ash falls from the sky as the basic material, embers drop as random contested shards, and smoldering craters and units feed a layered resource system. Each faction values resources differently.

**Light** (`Light/`)
Light sources and a light grid that track which parts of the map are lit, the core resource of the game.

**Faction AI** (`AI/`)
A shared `FactionAI` base with faction-specific behaviour for the Ashborn and the Cult.

**Combat & abilities** (`Combat/`)
Teams, commanders, attack logic and command costs. Abilities like Ignite, Ambush, Curse, Rally Light, Repair and Shield Wall all build on one `UnitAbility` base, so new abilities are easy to add.

**Status effects** (`StatusEffects/`)
Effects like Ash-Choked, Cursed, ash hazards and ash clouds when units die.

**World** (`World/`)
Map generation and 3D visuals.

## Tech
Unity 3D · C# · Git

## Contact
Mihály Fábrik · misi.fabrik.21@gmail.com · [Portfolio](https://kriptykk21.github.io) · [LinkedIn](https://www.linkedin.com/in/mihaly-fabrik-dev/) · [GitHub](https://github.com/Kriptykk21)
