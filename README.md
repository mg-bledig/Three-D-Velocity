# Three-D Velocity: A Fighter Jet Flight Simulator For The Blind and Visually Impaired

## Table Of Contents
* [Introduction](#introduction)
* [Support The Project](#support-the-project)
* [Features](#features)
* [Background](#background)
* [Status](#status)
* [Documentation](#documentation)
* [What's new](#what's-new)
  * [Updating From Previous Versions](#updating-from-previous-versions)
* [Downloading the game](#downloading-the-game)
  * [Dependencies](#dependencies)
* [The Multiplayer Server](#the-multiplayer-server)
* [Parental Advisory](#parental-advisory)

## Introduction
In 2007, as I was watching "Top Gun," I thought to myself: "How cool would it be if a blind person could fly a fighter jet?" Until this time, there had been no fighter jet simulators that blind people could play. So, a handful of friends and I embarked on the journey to create the world's first ever fully accessible fighter jet simulation.

**We succeeded.** In 2010, my company at that time, BPCPrograms, released Three-D Velocity. It was complete with a story line and a minimally realistic fighter jet that the player controlled.

Over time, we improved the simulator, and then in 2012 decided to redo most of it to make it more realistic. We also remastered the sounds to make them more real. This is how Three-D Velocity version 2 was born. Unfortunately, we were not able to release TDV 2 as planned, and the company was later dissolved.

I decided to make TDV available as open source for two reasons. First, I feel that people can learn from what it has to offer. There is full support for flight controllers in this game, along with many other things that developers can benefit from. Second, flying a jet at mach-2 is a unique experience for blind people, and now that the company no longer exists, this is my best option to get TDV to people who will enjoy it.

## Features
Three-D Velocity is a real-time fighter jet simulation designed for blind and visually impaired people. Your craft is designed to get you out of the tightest of situations, provided that you are  willing to try daring maneuvers. Your jet is able to go at a top airspeed of mach 2, and is equipped with afterburner jets to give you that extra boost in speed that can mean the difference between a success or a bust.

The simulator features directional sound to let the blind player know of their current environment. Hear missiles rocketing toward your aircraft, the fire of surface-to-air guns, other aircraft speeding past, and completely engage yourself in a sky-lighting fight taking place fifty-thousand feet above sealevel.

Blind players can use auditory cross-hairs to lock on to other aircraft and land on runways and aircraft carriers. The radar reads out information using human-recorded speech, making for a clear, verbal readout of the surrounding objects which allow players to make split-second decisions.

Three-D Velocity even features a Radio Intercept Officer (RIO) who gives the player vital feedback during missions, allowing them to roll just in time to avoid being slammed by a missile or suffer damage to the aircraft because of a strafe from an enemy.

Best of all, the game is completely real-time!

Here are some of the features in the game:
- A realistic aircraft which you will pilot.
- Afterburner jets to assist your aircraft in achieving its top airspeed.
- Support for combat flight controllers.
- Force feedback support.
- Completely self-voicing (no screen reader is required.)
- Surround sound support.
- A variety of weapons, including guns, missiles, and active-radar-guided missiles which will follow their targets.
- A weapons radar to view all missiles coming towards your aircraft.
- Racing, Death Match, and Auto Play modes.
- Mission Mode to follow the story.
- A comprehensive [manual in HTML format](http://htmlpreview.github.io/?https://github.com/munawarb/Three-D-Velocity-Binaries/blob/master/docs/documentation.htm).

## Background
The goal in Three-D Velocity is to shut down the Cloning Malice project, which is a privately funded project whose sole goal is to harness the power of today's scientific advances to build a new breed of superhuman soldiers, each clones of one another. The first attempt to shut the project down failed, and the world finds itself faced with the horrors of this project once again as the scientist behind the project builds his army quicker than ever, and has become a formiddable thret to the world, making known his plans for world domination using his army of superhuman soldiers.

Three-D Velocity picks up after the first attempt failed. The player acts as Lieutenant Orion, a pilot at the center of an effort led by the United States to crash the project once again. The game follows Orion as he's sent on a mission to stage airstrikes on the project's headquarters.

## Status
"Is it abandonware?" Yes. I have no further plans for this game and will not be working on bug fixes and new features.

## Documentation
There's a training mode in the game that will help you get familiar with the basic concepts of TDV. [Full documentation can be found here.](http://htmlpreview.github.io/?https://github.com/munawarb/Three-D-Velocity-Binaries/blob/master/docs/documentation.htm)

## What's new
See the [changelog](changelog.md) for the Windows restoration changes in v2.44.1 and earlier release notes.

### Updating From Previous Versions
For the first restoration install, extract the Windows ZIP into a new writable folder. Older versions check the original distribution and will not offer the restoration.

The game and interactive dedicated server check the [latest stable GitHub release](https://github.com/mg-bledig/Three-D-Velocity/releases/latest). Close other copies of the game and server before accepting an update. The installer preserves the data folder and server settings, then restarts the application that requested the update. A server with redirected input skips the interactive check.

For maintainers, publish a stable release tagged `v2.44.1` with one Windows asset named `Three-D-Velocity-v2.44.1-Windows.zip`. Substitute the same three-part version in both names for future releases. Put the game, server, updater, libraries, configuration files, runtime assets, license and changelog directly at the ZIP root with their normal relative paths. Omit the player profile, source files, debug symbols and any enclosing folder. The updater checks the release asset's size and GitHub SHA-256 digest. The repository's `version` file and GitHub's automatic source archives are not update feeds.

## Downloading The Game
There are several ways to download TDV, depending on your situation and what you want.

If you find any bugs or have any suggestions, please post them on the [Issues Page.](https://github.com/munawarb/Three-D-Velocity/issues)

### Dependencies
TDV uses XAudio2 to output sound. XAudio2 is not guaranteed to exist on all systems, no matter how new. If you get an XAudio2 or DirectX error at startup, please download and install the [DirectX Web Installer from Microsoft](https://www.microsoft.com/en-us/download/details.aspx?id=35). TDV also requires .NET framework 4.7.2 or higher, which you should already have as part of regular Windows updates.

### I just want to play it
Download the Windows ZIP from [Releases](https://github.com/mg-bledig/Three-D-Velocity/releases). Extract the ZIP and run `tdv.exe` from the extracted folder. The same ZIP includes `TDVServer.exe` for hosting multiplayer games.

### Building the Windows restoration

Clone the restoration branch normally. The repository includes the runtime assets.

```powershell
git clone --branch restoration https://github.com/mg-bledig/Three-D-Velocity.git
```

Open `TDV/Three-D Velocity.sln` in Visual Studio 2022 with the .NET desktop workload and the .NET Framework 4.7.2 targeting pack. Restore NuGet packages and rebuild `Release | Any CPU`. Run `tdv.exe` from `artifacts/Release/AnyCPU/`.

The `assets/` directory contains `s/`, `maps/`, `tracks/`, `docs/`, both NVDA controller DLLs and `LICENSE` from [the original distribution](https://github.com/munawarb/Three-D-Velocity-Binaries/tree/8ca387d3a00bfaaf7283c499b398657a35cde8e5). The game project also stages Liam's `TDV/Audio/save_failed.wav` as `s/n/save_failed.wav`.

## The Multiplayer Server
Yes, you read that correctly! TDV contains a multiplayer server so you can fight other aircraft online. If you want to run the server, run the file TDVServer.exe in the binary distribution. For those of you who have the source code, the source code for the server is located in TDV/TDVServer. If you compile the server, the executable will be placed in `artifacts/Release/AnyCPU/` for Release | Any CPU.

To connect to someone else's server, launch the game and select "Multiplayer Mode" from the "Mode Selection" menu. You'll be asked for the IP address or domain to connect to, along with the call sign you wish to use on the server. You should allow ports 4444 and 4445 through your firewall, since these are the ports TDV will attempt to connect on.

Controlling the server is documented in the manual under the section "Running The Server."

## Parental Advisory
Three-D Velocity contains adult-oriented cut scenes and is not suitable for minors; parental guidance is advised.
