# Testing · STOP before owner verification

Source and staging: AstraF11/SpotRepair/src and AstraF11/SpotRepair/stage. Build.ps1 runs the offline tests before packaging. Test results, Compare022.txt, metadata.txt, layout.txt and TYRIMAS-LT.md are in AstraF11/SpotRepair. Baseline: AstraF11/SpotBaseline033. Backup: backups/2026-12-22-spot-033.

Reference: 0.2.2 confirmed by owner at 20:46 UK. The 0.3.2 CPU formula already matched. The new integration covers a residual OFF case and separates the order of the two Spot writes. No proof of the first affected version or GPU output. No installation or live test. Check the same directly lit surface, Direct Specular ON, level 100%, softness 0/100%, then level 100/50/0%, toggle OFF/ON, reset and persistence. A zero level masks softness.
