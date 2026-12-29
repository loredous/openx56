# Code signing policy

**OpenX56 releases aren't signed yet**, so Windows may warn about an unknown publisher. We plan to apply to the SignPath Foundation,
which signs open-source projects for free. Nobody there has reviewed or approved OpenX56.

These rules apply to every signed release once signing starts:

- Only files built from this repository's source code by its GitHub Actions workflow are signed. Files built on someone's own computer
  aren't, and neither are other projects' files.
- Every file carries the product name OpenX56 and the version of its release.
- An approver checks and approves each release by hand.
- Everyone with a role uses multi-factor authentication for GitHub and for the signing service.

## Roles

- **Authors** can change the source code: the project's maintainer.
- **Reviewers** check every change that comes from anyone else, build scripts included: the project's maintainer.
- **Approvers** approve each signed release: the project's maintainer.

## Privacy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person
installing or operating it. OpenX56 has no feature that does so. Presets, profiles and backups stay in `Documents\OpenX56` on your PC.
