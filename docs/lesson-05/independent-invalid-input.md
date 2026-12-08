# Lesson 05 — Independent invalid-input regression

The previous 94 cases covered missing fields, nonpositive integer capacity, chronology, and invalid category IDs. They did not cover a nonempty numeric capacity that cannot bind to an integer. A fractional value is different from a missing value or an integer outside the permitted range.

`CreateEvent_RejectsFractionalCapacityWithoutPersisting` is an independent xUnit `[Fact]`. It signs in as Organizer, takes an antiforgery token from the real Create form, and submits `Capacity=1.5` with otherwise valid inputs. The HTTP client can submit the decimal even when the native number control would prevent normal form submission. The fixture uses the actual MVC pipeline and isolated SQL Server.

| Check | Expected | Observed |
| --- | --- | --- |
| POST `/Events/Create` | Redisplay Create without saving | HTTP 200 with the form |
| Capacity error | A field validation error for the failed integer conversion | `The value '1.5' is not valid for Capacity.` and a field message bound to Capacity |
| SQL Server count | No additional event | The count before and after submission matched |

The case guards against accepting, truncating, or rounding a fractional capacity into a valid integer and persisting a draft based on a different value from the one submitted. xUnit listed and executed the test in the targeted run. Both new exercise tests passed, and the full suite reported **96 passed, 0 failed, and 0 skipped**. [HTTP test source](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)


## Independent exact-equality chronology regression

The original parameterized HTTP test already checked equality and an earlier end time, and the existing decimal-capacity case remains in the suite. The separate corrective test `CreateEvent_RejectsEqualTimesAndPreservesFormAndEntireDataset` checks the complete redisplay and persistence boundary.

| Start | End | Observed HTTP and validation | Observed SQL |
| --- | --- | --- | --- |
| 2027-01-10 10:00 | 2027-01-10 10:00 | 200, “End date and time must be after start date and time.” All seven submitted values redisplayed. The original ordered category options and the Academic selection were present. | Full ordered Events snapshot matched. |
| 2027-01-10 10:00 | 2027-01-10 09:00 | 200, same message and redisplay assertions. | Full ordered Events snapshot matched again. |

The exact-equality case protects the strict ordering rule. A validator that only rejected times earlier than the start would still pass the second case while accepting a zero-duration event. xUnit discovered and ran the corrective case in isolation and in the full suite. [Organizer event HTTP tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)
