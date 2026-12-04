# Scanner LiDAR: Urban Traffic Simulator

A real-time virtual LiDAR sensor in Unity, used to drive cars through a 3D city. B.Sc. thesis project.

[![Watch the demo](https://img.youtube.com/vi/Is6zfoQXKys/hqdefault.jpg)](https://youtu.be/Is6zfoQXKys)

## What it does

- A car-mounted LiDAR scans the city and draws what it sees as a live point cloud.
- The points are grouped into objects: road, vehicles, traffic lights, signs, police officers, pedestrians and buildings.
- The car reacts to what it detects: it stops at red lights, obeys signs and a traffic police officer, and can park itself. AI-driven cars fill the streets around it.
- Each driver has a personality (normal, cautious, aggressive, distracted, drowsy) that changes over time through a Markov chain.

## How it works

- **GPU raycasting:** a compute shader casts 8,192 rays per pulse against the city's triangles (Möller–Trumbore ray-triangle test).
- **Culling:** only the triangles near the car are sent to the GPU each scan, which keeps the scan fast.
- **Rendering:** up to 800,000 points are drawn directly on the GPU with a custom shader.

## Code

| Folder | Contents |
|---|---|
| `Assets/ComputeShaders` | The LiDAR raycast compute shader |
| `Assets/Scripts/Vehicle` | LiDAR sensor, car controller, Markov driver behaviour |
| `Assets/Scripts/Traffic` | Object classification, traffic lights, signs, police, AI cars |
| `Assets/Scripts/Parking` | Automatic parking |
| `Assets/Shaders` | Point cloud shader |

**Tech:** Unity, C#, HLSL compute shaders

*This repository contains only the source code. The 3D city, models and scenes are not included, so it is not an openable Unity project.*
