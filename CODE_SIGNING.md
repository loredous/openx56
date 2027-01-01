# Code signing policy

> **SignPath doesn't sign releases yet.** It only accepts projects that already have a release, so we'll apply after the first one.
> Until it approves OpenX56, GitHub Actions signs releases with OpenX56's own certificate, called *OpenX56 (self-signed)*. Windows doesn't trust
> that certificate, so it may warn about an unknown publisher. The driver's installer trusts it only while installing. The rest of this page describes how signing will work after approval.

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

Windows shows **SignPath Foundation** as the publisher of OpenX56. The foundation signs open-source projects for free, after checking that each
file was built from the project's public source code. It doesn't develop or support OpenX56.

These rules apply to every signed release:

- Only files built from this repository's source code by its GitHub Actions workflow are signed. Files built on someone's own computer
  aren't, and neither are other projects' files.
- Every file carries the product name OpenX56 and the version of its release.
- An approver checks and approves each release by hand.
- Everyone with a role uses multi-factor authentication for GitHub and for the signing service.

## Roles

- **Authors** can change the source code: [loredous](https://github.com/loredous).
- **Reviewers** check every change that comes from anyone else, build scripts included: [loredous](https://github.com/loredous).
- **Approvers** approve each signed release: [loredous](https://github.com/loredous).

## Privacy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person
installing or operating it. OpenX56 has no feature that does so. Presets, profiles and backups stay in `Documents\OpenX56` on your PC.
