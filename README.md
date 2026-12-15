# Titanica

![Titanica title screen](Docs/screenshots/title.png)

**Be the giant. Or be the mage who sends the army.**

**[Download for Mac](https://github.com/AshtonWild/Titanica/releases/latest)** (Apple Silicon and Intel). The release page explains how to open it the first time and how to play online with a friend.

Titanica is a first-person giant game made in Unity 6. You are a huge chained ogre standing outside a castle in the mountains, and armies of wobbly skeletons, werewolves, rock golems and wild animals pour out of the gate to bring you down. Fight them with your bare hands:
- slam them into piles of bones
- grab one and crush it
- throw it at its friends
- flick it across the field
- clap a whole squad flat

Everything is a physics ragdoll. Enemies stagger, tumble, get back up and shatter when they land. No two fights look the same. Your hands have no cooldowns; the special powers do.

Werewolves sprint at you and latch onto your arms, bleeding you until you shake them off by pressing the random letter that pops up on screen.

After every round the **goblin court** deals you three cards face down: a king, a queen and a jack. Pick one blind:
- **Kings** grant a new power: **Roar** (the camera swings out as the giant throws his head back and screams, and enemies freeze and shake in fear), **Rage** (super fast, trample everything, red vision), **Giant Leap** (jump and crash down on them) or **Boulder** (rip up a rock and hurl it).
- **Queens** grant a blessing: stone skin, bigger hands, a heal or longer legs.
- **Jacks** are tricksters. Usually it's a curse, like **five times the enemies** next round or a werewolf pack. Sometimes it's a jackpot.

Every few waves the ground splits and the **Earth Golem** climbs out: a floating-rock golem bigger than you. It lumbers toward you, hurls rocks at your face and stomps the ground in a spray of dust and stones. Look right at a rock as it arrives and you swat it away. Get too close and it shoves you back. Smashing it barely makes it wobble. Aim at its head, body, arms or legs and **flick** each part off; that piece breaks away and goes flying. It only falls when every piece is gone.

You heal 10% after every wave, and every goblin card heals another 10% on top of what it does.

Play alone against endless waves, or bring a friend online. One of you plays the titan, the other plays the **mage**, a wizard riding a cloud above the battlefield. The mage can't be killed; a swat from the titan just sends the cloud tumbling. Every time the mage's army is wiped out, the mage drafts a bigger one and picks two of four upgrades. During the round the mage throws lightning that blinds the giant, and saves a fireball that stuns the giant once a round. The titan has to survive ten rounds; the mage has to bring the titan down first.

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
  - powers from the goblin cards: V roar, T rage, Space leap, B boulder (each has a cooldown)
  - earth golem: look at its rocks to block them, aim at a part and press F to flick it off
  - a werewolf on you: press the letter shown on screen
- **Mage**:
  - WASD to fly, mouse to aim
  - Space to climb, Shift to sink
  - left click to throw lightning (blinds the giant)
  - right click to cast the fireball (once a round)

## The mage's army

| Unit | Slots | Notes |
| --- | --- | --- |
| Minion | 1 | Cheap and quick. Dies to anything. |
| Rogue | 1 | Fast. Hard to catch. |
| Warrior | 2 | Slow, but shrugs off one slam. |
| Brute | 4 | Huge. Hits like a cart. Takes two slams. |
| Werewolf | 3 | Sprints in, latches on, bleeds the titan. |
| Golem | 5 | Living rock. Three slams. Crushing blows. |

Each round adds five more slots. Upgrades include more units per round, armor, faster marching, sharper weapons, a longer fireball stun, faster and more blinding lightning, harder-bleeding werewolves and free werewolves every round.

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
| Stylized 3D Monster (Pixelius Vita, free trial): werewolf, golem, earth golem boss | `Assets/Stylized3DMonster/` |

Then run **Titanica → Build Battlefield** from the menu bar. It generates the whole scene, `Assets/Scenes/Battlefield.unity`, and you can press Play.

### Online play

Online play needs the project linked to a Unity Cloud project, so Relay join codes work. Without that, hosting falls back to your local network, and the mage joins by typing the host's IP address.

## Included free art

- [KayKit Skeletons](https://kaylousberg.itch.io/) by Kay Lousberg (CC0)
- [Kenney Nature Kit](https://kenney.nl/) (CC0)
- Lilita One and Nunito fonts (SIL Open Font License)
- Ragdoll Helper by BzSoft (Unity Companion License)
