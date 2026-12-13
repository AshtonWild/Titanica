# Titanica

![Titanica title screen](Docs/screenshots/title.png)

**Be the giant. Or be the mage who sends the army.**

Titanica is a first-person giant game made in Unity 6. You are a huge chained ogre standing outside a castle in the mountains, and armies of wobbly skeletons, warriors and wild animals pour out of the gate to bring you down. Fight them with your bare hands:
- slam them into piles of bones
- grab one and crush it
- throw it at its friends
- flick it across the field
- clap a whole squad flat

Everything is a physics ragdoll. Enemies stagger, tumble, get back up and shatter when they land. No two fights look the same.

Play alone against endless waves, or bring a friend online. One of you plays the titan, the other plays the **mage**, a small wizard on the battlefield. Between rounds the mage drafts an army and picks upgrades. During the round the mage runs around the giant's feet casting bolts, and saves a fireball that stuns the giant once a round. The titan has to survive eight rounds; the mage has to bring the titan down first.

## Screenshots

| | |
| --- | --- |
| ![The giant slams the ground](Docs/screenshots/slam.png) | ![First person, holding a tiger](Docs/screenshots/grab.png) |
| The giant knuckle-slams a squad into bones. | First person: grab whatever's in reach (even a tiger). |
| ![The mage's draft screen](Docs/screenshots/mage-draft.png) | ![The mage's army marches at the giant](Docs/screenshots/mage-battle.png) |
| The mage drafts an army and picks an upgrade between rounds. | The mage's army marches on the giant. |

## Modes

- **Solo**: endless waves of enemies, with Pip the dragon to teach you the moves.
- **Practice as mage**: play the mage against a computer-controlled giant. Works offline, no code needed.
- **Host online / Join as mage**: two players over the internet. The titan hosts and gets a short join code to send to the mage.

## Controls

- **Titan**:
  - WASD to walk, mouse to look
  - R or left click to slam
  - G to grab
  - E to throw
  - F to flick
  - Q to poke
  - C to clap
- **Mage**:
  - WASD to run, mouse to aim
  - Space to hop
  - left click to cast a bolt
  - right click to cast the fireball (once a round)
  - dodge the hands!

## The mage's army

| Unit | Slots | Notes |
| --- | --- | --- |
| Minion | 1 | Cheap and quick. Dies to anything. |
| Rogue | 1 | Fast. Hard to catch. |
| Warrior | 2 | Slow, but shrugs off one slam. |
| Brute | 4 | Huge. Hits like a cart. Takes two slams. |

Each round adds more slots. Upgrades include more units per round, armor, faster marching, sharper weapons, a longer fireball stun and faster bolts.

## Setup

The project needs **Unity 6000.6.7f1** (Unity 6) with URP.

Some art comes from Unity Asset Store packs whose license doesn't allow sharing them publicly, so they are **not in this repo**. Get them from the Asset Store and import each into its default folder:

| Pack | Folder |
| --- | --- |
| Realistic 3D Giant Character (Rallba) | `Assets/Rallba/` |
| Medieval Castle (Advance Studios) | `Assets/Advance Studios/` |
| Mountain Terrain rocks and tree | `Assets/Mountain Terrain rocks and tree/` |
| Animals FREE (ithappy) | `Assets/ithappy/` |
| Simple Hands | `Assets/SimpleHands/` |

Then run **Titanica → Build Battlefield** from the menu bar. It generates the whole scene, `Assets/Scenes/Battlefield.unity`, and you can press Play.

### Online play

Online play needs the project linked to a Unity Cloud project, so Relay join codes work. Without that, hosting falls back to your local network, and the mage joins by typing the host's IP address.

## Included free art

- [KayKit Skeletons](https://kaylousberg.itch.io/) by Kay Lousberg (CC0)
- [Kenney Nature Kit](https://kenney.nl/) (CC0)
- Lilita One and Nunito fonts (SIL Open Font License)
- Ragdoll Helper by BzSoft (Unity Companion License)
