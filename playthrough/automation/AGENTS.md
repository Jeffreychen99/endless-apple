# Gameplay automation development

This subtree contains tracked reusable playthrough code/tests. Follow repository and tools/AGENTS.md session, privacy and native-control contracts. Personal configuration in `../scripts/{hunts,gathers,dailies,quests}.json` and launchers in `../scripts/*.command` remain ignored by Git. Credentials locations, runtime state and run history stay outside this subtree. Runtime clients must not depend on Python automation.

Use package-qualified imports. Direct CLI boundaries may add only the repository root to sys.path; production modules must not inject sibling directories or mutate the global import search path.

Offline tests: python3 -m unittest discover -s playthrough/automation/tests -v. Native controller assertions use client/scripts/validate.py with targeted playtest/ground-resources suites. Never log in or restart a session merely to validate a refactor. Tooling/automation remaining work stays in playthrough/TODO.md; capability documentation describes implemented behavior. Preserve one-session ownership, acknowledged safe shutdown, write-ahead uncertain-transaction reconciliation and protected gear.
