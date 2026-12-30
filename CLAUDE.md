# How we work here

- `main` is always up to date and always works.
- Every new feature starts from the latest `main` on its own branch, `feature/<short-name>`.
- It is built and tested on that branch, tests included. The Windows build on GitHub has to pass too.
- Only then it is merged back into `main` and pushed. The feature branch is deleted afterwards.
