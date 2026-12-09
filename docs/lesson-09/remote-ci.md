# Lesson 09 remote CI evidence

## Successful run

[CEMS CI run 48398039283, attempt 1](https://github.com/Gabriel2330/CampusEvents/actions/runs/48398039283) completed successfully on 2026-12-09. GitHub identifies the event as `pull_request`, with `lesson-09` head `3d8ad504e6148ab8511b4236ff207db9df6510ce`. The packaged SHA `19626c20dbd01e5628fcbda98bc2e9f3a7cea0e6` is the PR integration commit. GitHub lists the Lesson 08 baseline and the Lesson 09 head as its parents. The [build-test-publish job](https://github.com/Gabriel2330/CampusEvents/actions/runs/48398039283/job/148639774153) reported success for LocalDB startup, restore, build, SQL/HTTP tests, TRX upload, publish, checksum and Release upload.

| Evidence | Verified result |
| --- | --- |
| `cems-test-results-48398039283-1.zip` | ID `16332262318`. Download SHA-256 `563ad9bb8b7c54f6db49ab27d7d01857e5abc57da0051dabd7cb7d40e87c5971` matches GitHub. |
| `CemsCi.trx` | 207 total, 207 executed, 207 passed, zero failed and zero omitted. All 207 individual result records passed and matched the last local closeout TRX by case name. Execution window 20:31:06–20:33:02 UTC. |
| `cems-release-19626c20dbd01e5628fcbda98bc2e9f3a7cea0e6.zip` | ID `16332187341`. Download SHA-256 `5c1608097379bd82e9fc438a39c5c68e895f7ae3f943982258fabf01932259a9` matches GitHub. |
| Inner `cems-release.zip` | SHA-256 `e284036b4eba6a2c983685f96f0a56fca52d40d203d67c3d382900ae98925d10` matches `cems-release.sha256` published alongside the inner ZIP by the workflow. |

The inner ZIP contains 80 entries. Inspection confirmed the application DLL and Windows launcher, dependency and runtime manifests, EF Core SQL Server, Identity and SqlClient libraries, the static endpoint manifest and `wwwroot` assets, configuration files and IIS `web.config`. It is framework-dependent and declares .NET and ASP.NET Core 10. Production startup additionally requires protected `ConnectionStrings:DefaultConnection` and an approved `Scheduling:TimeZoneId`. The packaged appsettings contain logging and host settings. The configuration, archive names and text-pattern scan found no credential values, seed accounts, key files or database backups. The downloaded application was inspected without launching it.

## Artifact uploader warning

The job annotation reports that `actions/upload-artifact@v4` targets deprecated Node.js 20 and was forced to run on Node.js 24. Both upload steps succeeded. The proposed follow-up is to update both uploader steps to stable `actions/upload-artifact@v7.0.2`, which declares Node.js 24 natively. The version retains the workflow's `name`, `path`, `retention-days` and `if-no-files-found` inputs, with ZIP archiving enabled by default. Validate both uploads on the GitHub-hosted Windows runner in a separate positive run before combining that change with the failure experiment. [Stable release](https://github.com/actions/upload-artifact/releases/tag/v7.0.2) · [Action manifest](https://raw.githubusercontent.com/actions/upload-artifact/v7.0.2/action.yml)

## Failure-gate exercise: completed

The exercise used temporary branch `ci-failure-gate-20261209` and [draft PR #2](https://github.com/Gabriel2330/CampusEvents/pull/2) targeting `main`. The PR was closed without merge after the recovery run. The temporary local and remote branches were deleted. `lesson-09` remains at `3d8ad504e6148ab8511b4236ff207db9df6510ce`; no deliberate test or experiment commit was added to it.

### Deliberate failure

[Failure run 48401390430, attempt 1](https://github.com/Gabriel2330/CampusEvents/actions/runs/48401390430) used head `48d26fc91e8197ea082c83afc3525cde54cd2457`. Restore, Release build, and isolated LocalDB startup succeeded. The test step failed on the single temporary assertion in `CampusEvents.Tests.DeliberateCiFailureGateTest.DeliberateFailure_ProvesReleasePublicationIsGated`. Its [TRX artifact](https://github.com/Gabriel2330/CampusEvents/actions/runs/48401390430) is `cems-test-results-48401390430-1` (artifact ID `16331914941`): 208 executed, 207 passed, 1 failed, 0 not executed. The `Upload test evidence` step succeeded because it uses `if: always()`. `Publish tested Release`, `Package Release and record SHA-256`, and `Upload tested Release artifact` were all skipped. GitHub listed no Release artifact for this run.

### Reverted assertion and recovery

[Recovery run 48402485430, attempt 1](https://github.com/Gabriel2330/CampusEvents/actions/runs/48402485430) used head `c2992697d69be5737327a9c69517275435b5247d`, which removes the temporary test file. All workflow steps succeeded. Its [TRX artifact](https://github.com/Gabriel2330/CampusEvents/actions/runs/48402485430) is `cems-test-results-48402485430-1` (ID `16332269752`): 207 passed, 0 failed, 0 not executed. All 207 test case names match the previous positive run 48398039283: 0 missing and 0 added. This confirms the original 207 tests were preserved.

The recovery run published both artifacts:

| Artifact | GitHub ID | Verified result |
| --- | --- | --- |
| `cems-test-results-48402485430-1` | `16332269752` | Download SHA-256 `ef9fea49ff940269641a10a0bf050d5ee0771aaad89c78eab3f47adc14c8bf9a` matches GitHub's artifact digest. |
| `cems-release-7689c9ad5c2232401de06b9717311eca1e186a3c` | `16335495151` | Download SHA-256 `93e92161b73b7c3487fffa343a44652a618d57cf9103db7591ea51535b470022` matches GitHub's artifact digest. |

The inner `cems-release.zip` contains 80 entries, including the application DLL, `.runtimeconfig.json`, `.deps.json`, `wwwroot` assets and IIS `web.config`. Its SHA-256 is `0c39b639c6452142fe8ea04e2e29038a06bf88968acde4b3fb289f3539b95811`, equal to the workflow's `cems-release.sha256`. Verification downloads were temporary and removed. Neither run launched the package against `CampusEventsDb`; CI uses isolated LocalDB.

The Lesson 09 CI failure gate and recovery exercise is complete. Branch protection, approved deployment and AC-012 live acceptance remain separate pending items.
