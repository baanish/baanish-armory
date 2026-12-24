# Design notes

This page explains why each weapon works the way it does. The [README](../README.md) lists the stats, and the [build guide](BUILD.md) describes the code and assets. Statements about stock behavior come from reading the game's code.

## SAAM-18 Karambit

### What it is for

Karambit kills cruise missiles by volume. It is modeled on Raytheon's Peregrine: half an AMRAAM's length and under half its mass. A Revoker or Vortex carries 20 and an Ifrit 28, so one aircraft can answer a whole salvo.

It is meant for holding airspace you already own, over a base or against cheap opponents. It turns badly, a jet that beams it with its ECM on can shake it off for good, and its external racks raise a stealth jet's radar cross-section. That makes it a poor weapon against real fighters.

The AI rarely fires it. An AI pilot shoots at a missile only when the target's value times the kill probability exceeds the round's cost. At $650,000 a round, an AGM-99 worth $1.25 million needs a kill probability above 52%. Fighters also have an anti-missile role weight of 0, so AI fighters seldom pick cruise missiles. Karambit is a player's weapon.

### Why it has its own seeker

Stock missiles can kill a cruise missile once something tracks it. The problem is finding a sea-skimmer, and the stock radar seeker cannot do that job. Karambit replaces it with `KarambitSeeker` for five reasons.

1. **A radar looking down at a sea-skimmer sees mostly clutter.** A radar above its target adds clutter of `min(S, 1000) * dH / (S * h)`, where `S` is slant range, `dH` is the radar's height above the target and `h` is the target's radar altitude. The signal is `maxRange / S * RCS^0.25` minus that clutter times the radar's clutter factor. With Karambit's radar and a cruise missile at 10 m with 0.005 RCS, a seeker 3 km above at 4 km range gets a signal of about -5 and cannot lock. From below it locks out to about 8 km. The stock seeker flies at the lead point, can only loft upward, and never drops below its target. Karambit flies 3.048 m above the surface, below the stock 6 to 12 m sea-skimmers, and looks up. Its radar math copies the stock formula. The gain comes from the flight path.
2. **The stock seeker has no terrain avoidance.** It only keeps its aimpoint above sea level. Flying at 10 ft over land needs to look ahead, so Karambit probes terrain 6 s ahead and checks its turning path for obstacles, as the stock cruise missiles do.
3. **Salvo shots would die with their targets.** The stock seeker detonates when its target is destroyed and drops a target whose datalink position is more than 2,000 m off. In a 20-round salvo, every shot whose target another shot already killed would self-destruct. Karambit keeps flying and takes the strongest qualifying return within 1,500 m of its cue. It switches back to its designated track if that track becomes visible again. A round jammed off an aircraft does neither ([Jamming](#jamming)).
4. **Low-level locks break often.** The stock seeker clears its target as soon as terrain or the horizon blocks the return, and it will not reacquire a weak target inside 250 m on the Scythe. At 3 m over waves and hills, short line-of-sight breaks are normal. Karambit holds an eligible target for 4 s without a return and has no reacquire limit.
5. **The seeker field favors looking up.** The stock field is a circular cone. Karambit's field reaches 60 degrees to either side, 10 degrees down and 60 degrees up, because the missile flies under its targets.

None of these can be reached by tuning the stock seeker's settings. The first three need a different `Seek`.

### Cues

A selected track tells the missile where to look. The stock seeker adds a random offset of up to 200 m to its first cue and replaces cues more than 80 degrees off the nose with a point ahead. Karambit does neither. It seeds the cue from faction tracking, refreshes it each second while the track holds, and extrapolates the last known velocity after that. A stale cue can drift away from its missile. Both differences are deliberate.

### It turns badly on purpose

Cruise missiles weave gently, so Karambit does not need to turn well. Its turn rate is capped at 10 degrees per second and 12.5 g. These caps keep it from being a dogfight missile.

### Jamming

Jam tolerance is 0.60, with no home-on-jam. Chaff adds interference during an active lock, though no stock aircraft carries it. Cruise missiles do not jam, so this only weakens it against aircraft.

An aircraft's own ECM takes a fixed 8 off its return, and the return grows with the aircraft's speed along the line to the missile. By the stock formula, ECM hides the aircraft only while that speed is below about 14 to 35 m/s, so the pilot has to beam the missile too.

A round fired at an aircraft gets one chance against jamming. If jamming breaks its lock, or hides the target for more than 4 s before the first lock, the round never locks anything again. It stops taking its side's track and holds its heading, with no target and no proximity fuse, until it self-destructs. Steering for the aircraft's predicted course could still hit one that flies straight. Otherwise it would lock the same aircraft again when the jamming stopped, or hit a wingman instead. While the target jams, the round does not look for another one. It can still recover a target it lost behind terrain, and a round fired at a missile keeps its fallback.

### External racks cost drag, mass and RCS

Internal bays add no drag, rack mass or radar cross-section, as on every stock bay. External racks carry a penalty on purpose: each pair of rounds adds a 75 kg rack and 0.225 drag, so a loaded four-round rack weighs 510 kg with 0.45 drag. An empty rack keeps its mass, empty drag and RCS while mounted, and RCS adds straight to the aircraft's. Four empty four-round racks on an Ifrit add 0.12 RCS after the salvo is gone.

### Speed and drag

The motors add 700 m/s to a 90 kg round over 12.86 s, so a low-altitude shot from a subsonic launcher peaks near Mach 2.1 (about 700 m/s) as the sustainer burns out. Nothing caps the speed: a faster launch, a dive or the thinner air at altitude takes it past Mach 2.1.

The round also carries more drag than the Scythe it is built from: 0.011 more at every angle, and a supersonic drag of 0.7. The amounts are fitted so a burnt-out Karambit loses speed like the stock AAM-36 Scimitar, both near sea level and at 10,000 m. It arrives fast at a cruise missile that flies toward it, and it has little left for a fighter that turns away.

### Listed range

The listed range is 8 nautical miles (14,816 m). AI pilots fire inside it, and an LRMC-4S Saboteur looks for its extra targets inside it. It is set by what the round can catch: near sea level it runs down a target flying away at 150 m/s from about that far, and a faster jet only from closer. It does not limit guidance. A cruise missile that flies toward the launcher can be hit from about 44 km.

## AGK-4 Lance

### Speed, not warhead

A stock Kingpin already kills every SPAAG in one hit. Its problem is flight time. From a hover it takes about 21 s to cover 8 km, while the SPAAG's 30 mm gun shoots down rockets and gives triple priority to one aimed at itself. The Lance covers the same distance in about a third of that time.

The extra pierce is for heavy tanks. A Kingpin needs two square hits on a Spearhead's turret. A Lance kills it with one hit within about 53 degrees of square, and it kills the Spearhead hull and every Type-12 part at any angle. Speed does not add damage, because pierce is a flat number scaled only by impact angle.

### Hidden from SPAAG spotters

SPAAG and CIWS spotters ignore anything moving faster than 2,000 m/s, or 1,000 m/s for the CRAM truck. The motor is sized so a helicopter's shot peaks just under 2,000 m/s. A slow launcher's Lance stays visible, so a SPAAG gets a chance to shoot it. A fast jet's Lance passes the cutoff and stays hidden until it slows down. Thrust, burn time and mass all move the peak, so recheck the helicopter peak after any motor change.

### Pierce stays at 3,000

Ship hulls have damage tolerances of 250 to 2,000, against 3 or 4 for tanks. A Lance destroys the ship part it hits, such as a magazine, turret or radar, and barely scratches the hull. One-shotting a destroyer's bridge or radar would take about 10,500 pierce. That would also one-shot patrol boats and kill a corvette in three hits, which would make the Lance a ship weapon. Pierce stays at 3,000 to keep it an anti-armor rocket.

### Listed max speed

Laser guidance leads the target using the weapon's listed `maxSpeed`. That value must match the rocket's real top speed. The Lance lists 2,200 m/s. Recheck it with any motor change.

### Range

The HUD's MAX and OUT OF RANGE come from the game's flight-model estimate, which runs until the rocket drops below 200 m/s. For a Lance that is far beyond anything you can lase. A laser rocket only locks a lased target within 15 km, so the laser lock sets the effective range, not fuel.

The hand-set `targetRequirements.maxRange` only tells the AI when to fire. It is 12,000 m, set by time of flight: a helicopter's shot at that range arrives in about 10 s.

### Fire armor

Every missile has 100 hit points, and lasers burn them down. The Lance uses the GPO-500's fire armor, 6 with tolerance 0.3, because a solid penetrator shrugs off heat. No ground laser can burn it down. Only the Medusa's laser can, and only at close range.

### No radar cross-section penalty

A larger RCS looked like a natural drawback, but no SPAAG or CIWS has a radar. They spot by sight. A pod's RCS adds to the carrying aircraft's, so a bigger one would mostly penalize stealth jets against SAM radars. The four-round pod, the price and the narrow 4-degree launch circle carry the drawback instead.

### Pod drag and RCS

The game does not derive drag or RCS from the pod's shape. Each mount has hand-set values. The Lance pod has about half the Kingpin pod's frontal area and a pointed front, but twice its length adds skin friction, so its drag is 0.08 against the Kingpin pod's 0.1. Its RCS is 0.005, like the Lynchpin pod: slimmer and pointier, but longer from the side.

## Eyeball-XL

### The loadout trade

Eyeball-XL is a bigger Eyeball with a real loadout cost. It fits only the Medusa's outer wing pylons, one missile per rack, so you get two XLs where those pylons could carry four ARAD-116s. The inner pylons stay free, and it cannot go in an internal bay. Its sensor is passive optical only, with no active radar.

### No launch warning

Enemy aircraft get no warning when an XL launches. A brief optical-lock warning without homing was considered. It could be a fair drawback or a free decoy, especially if it warned every aircraft on the map, so it is not in the mod.

## LRMC carriers

### Why a carrier

The carrier takes two to four stock missiles most of the way to a distant target and lets them go 5 miles out, where they cannot be outrun. It cruises subsonic and low, on the stock ALM-C450's terrain-following cruise, so one 600 s burn carries it 180 km and it stays hard to see on the way.

### An ambush weapon

The target's missile warning stays silent until the carrier is inside 15 miles, and AI pilots, who evade from the same warning list, stay unaware until then too. From 15 miles in, the warning sounds and the carrier shows on the target's radar warning receiver.

### Release by distance, not by sight

On a tracked target the carrier releases at 5 miles across the ground, whether or not it can see the target, so its missiles have room to turn and find the target after a crest. Low over hills that is also its weakness: a missile released behind a ridge can fly into it.

### It climbs only for a high target

A carrier that has lost its side's track of the target releases only on a hostile aircraft within 5 miles and 60 degrees of its nose. From low level nothing higher than about 7,000 m ever comes inside that zone, so a carrier sent at a jamming EW-25 at 9,000 m would pass under it with its missiles still aboard. For a target above 6,000 m the carrier therefore climbs, late and at no more than 14 degrees, to within 6,000 m of the target's height. Against one at 9,000 m it leaves the deck about 28 km out and releases near 3,000 m. Below 6,000 m, and against anything on the surface, it never climbs.

### Jamming ends the attack

A carrier whose lock is lost to jamming flies on without a target for the rest of its flight, as a stock SARH missile never relocks. It falls back to the carrier's fired-without-target mode: it releases only if a hostile aircraft comes within 5 miles and 60 degrees of its nose.

### Inert body

The carrier carries no warhead of its own. A carrier that never releases does no damage, and the loadout panel shows the payload's damage instead.

### One carrier per bay hardpoint

Folded, the carrier is 1.94 m across and 0.88 m tall. The Darkreach's bays take one carrier per hardpoint, six in all: a sweep of shifted, staggered, nested and rolled layouts found none that fits a second carrier with the doors shut and a clear drop for every carrier. The AB-4's forward and rear bays would take one carrier each, too few to give up a bay for, so the AB-4 carries them on its wing pylons only. A narrower fold does not help. With the tail fins folded down the flanks at full span, the stowed carrier is 1.24 m wide but 1.15 m tall, and the Darkreach's outer bays take none. Cut short to end at the belly line, the fins leave it 1.24 m wide and no taller than the body, and still no bay takes a second carrier per hardpoint. So the fins keep their full span and fold flat across the top.

### Suppression: the Saboteur and the Q-4D

The LRMC-4S Saboteur and the Q-4D (Suppression) drone put a missile warning on several aircraft at once. They carry the stock Karambit round at full strength: it already turns worse than any other air-to-air missile, at 10 degrees per second and 12.5 g against the Scythe's 20 and 30, so a fighter that defends escapes it. A target that ignores the warning still dies, which is why the warning works. A weaker copy would only add a second missile to keep in step.

The Saboteur holds two Karambits nose to tail in each bay, where the Interloper holds one Scythe: a Karambit is half a Scythe long. It releases its four rounds 0.3 s apart, as the Trojan does, so a tandem pair cannot collide, and spreads them over its target and the nearest other hostile aircraft. Its price follows the carrier rule, two ALM-C450 airframes plus the rounds, $5.60m. Per round delivered that is about three fifths of the Interloper's.

The Q-4D (Suppression) is the game's own airdropped Q-4D (A2A) drone with a different loadout: two Karambits on each main-bay hardpoint and one on each IRM-S2 bay hardpoint, six in all. The IRM-S2 seat is 2.55 m long, too short for a tandem pair. The drone keeps the stock drone's $18m price, which also leaves its missiles out. Player Q-4Ds pick the same two bay mounts.
