# How we work here

- `main` is always up to date and always works.
- Every new feature starts from the latest `main` on its own branch, with a short plain name such as `menu-cleanup`.
- It is built and tested on that branch, tests included. The Windows build on GitHub has to pass too.
- It is merged back into `main` only when the owner says so, never before, even if everything passes. The feature branch is deleted afterwards.
- `Start.cmd` runs the newest branch that isn't merged yet, or else `main`. So push the branch before asking anyone to try it.
