# Fresh-clone rehearsal and visual regression, 7 Dec 2026 (P3-QA-03, P3-QA-05)

**Commit rehearsed:** `b2b4f2819` (branch `myt1x54/scenario-testing`, the base of `sannan47/p3-final-polish`). **Machine:** Windows 11 laptop, AMD Radeon integrated plus GTX 1050 Ti, Unity 6000.5.10f1 with Android support. Clone at `D:\ProcSenseWork\fresh-clone-7dec`.

## QA-03: clone to APK

| Step | Command | Result | Time |
|---|---|---|---|
| Clone with Git LFS | `git clone --branch myt1x54/scenario-testing <repo>` | 26 LFS files, 312 MB | 6 min |
| Restore script | `tools\setup\restore_environment.ps1` | Tools ok. 4873 of 4922 files match the manifest; **49 differ** because `tools/setup/asset_manifest.json` was last regenerated on 25 Nov and 108 Unity files changed after that. The clone is complete; the manifest was stale. Regenerated on this branch | 1 min |
| Unity import and EditMode | `Unity -batchmode -runTests -testPlatform EditMode` | 600 passed, 1 failed | 4 min |
| PlayMode | same, PlayMode, `-force-d3d11` | 380 passed, 1 failed | 15 min |
| Demo APK | `task unity-build -- demo` | `ProcSense-demo.apk`, 307 MB, SHA-256 `4D712C8482E2813C7417BC38CA1373EE5DADAEEE9E10595AA11DC22FFD353570` | 10 min |

The two failures were already failing at the rehearsed commit, and both are fixed on `sannan47/p3-final-polish`:

- `QuestTest30NovTests.Pointing_past_the_edge...`: the wall check ray-casts the physics world, so a room left open by an earlier test blocked the ray. The test now starts from an empty scene.
- `EquipmentDropTests.Gravity_does_not_pull_attached_sensors_off...`: the sensors ride the patient's arm, which moves out for the cuff, so "the sensor does not move" was stale. The test now checks that the sensor stays on its socket.

**Found on this machine:** with D3D12, batch PlayMode lost the GPU while rendering (`PatientTransportSceneTests.Photograph`, "device removal", twice). With `-force-d3d11` everything runs. `task unity-test` and `room_capture.ps1` now pass `-force-d3d11` on Windows.

## QA-05: room captures, base against branch

The fixed cameras of `unity/Tools/QA/views/` (46 views: patient bay, corridor, reception, theatre, exterior) were rendered in the clone (base) and in the branch, both on D3D11, and compared with `tools/setup/compare_captures.py`. Metrics for every view are in [visual_regression_7dec/](visual_regression_7dec/).

| Room | Views | Pixels changed by more than 24 levels | Reading |
|---|---|---|---|
| Patient bay | 12 | 0.3 to 2.0 % | Particle noise, plus the new IV pole, ECG cart and bedside items in `pb03_bed` |
| Corridor | 12 | 0 to 1.3 % | Particle and animation noise only |
| Reception | 8 | 0.2 to 0.5 % | Noise only |
| Theatre | 6 | up to 6.5 % | The new handover sign and floor ring, nothing else ([ot01](visual_regression_7dec/ot/ot01_wide_door_ref_clone_diff.jpg), [ot06](visual_regression_7dec/ot/ot06_floor_walls_ref_clone_diff.jpg)) |
| Exterior | 8 | 0 to 1.2 % | Noise only |

The first capture showed the handover sign too large: it left the frame from the door. Its font was halved after this capture. Menu screens (the "every P3 screen" half of QA-05) were not captured in this run.

Each sheet shows three panels: base, branch, difference × 4.
