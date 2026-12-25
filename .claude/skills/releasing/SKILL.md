---
name: releasing
description: Use when asked to release, ship, publish, tag or cut a version of Dungeon Master XIV, to write its release notes, or to redeploy the default relay, and when the Release workflow fails, a published version is bad, or players do not get an update.
---

# Releasing

Pushing an annotated `v*` tag that is on `main` does everything: `.github/workflows/release.yml` builds and tests,
redeploys the relay at the tag, checks it, publishes the pre-release and commits `repo.json`. It takes about 2
minutes. Never do those steps by hand, and never edit `repo.json`.

**Pushing the tag reaches people at once.** The relay restarts and keeps sessions only in memory, so every live
session ends, in every group, and DMs must host again. Nobody can see from here whether anyone is playing.

Shell variables do not last between tool calls, so set them again in each. Keep files in a temporary folder: nothing
here ignores them. While the protocol version is unchanged, the published plugin keeps working with the new relay.

## 1. Check

Merge the PR you were asked to release, once its checks pass:
`gh pr merge <n> --squash --match-head-commit <sha that passed>`. Then:

```bash
git fetch origin --tags
LAST=$(gh release list -L 1 --json tagName -q '.[0].tagName')   # last published: a tag may have failed to publish
git log --oneline $LAST..origin/main        # everything that will ship, not only the PR just asked about
git diff $LAST origin/main -- src/DungeonMasterXIV.Core/Net/ProtocolVersion.cs src/DungeonMasterXIV.Relay deploy
gh run list --workflow release.yml -L 3     # none still running
```

- **Read the body of each PR in the log,** for the notes and for what was tried in game. Ignore
  `chore(release)` commits.
- **Protocol version changed:** everyone on the old version is refused until they update. The notes must say so.
- **`deploy/relay-deploy.sh` changed:** the owner has to reinstall it on the VM first (`deploy/README.md`).
- **Version:** minor for a headline feature, patch for anything else. The tag is the only place it is typed.

Before going on, tell the owner:

1. the version, and what ships besides what they asked for;
2. that live sessions will end, and not to host until you say it is done;
3. anything on screen that nobody has tried in game, since no test covers the UI.

"Release it" is the go-ahead, so carry on without waiting. **Stop and ask only if** a game is on, one starts
within 15 minutes of the moment you would push the tag, or the protocol version changed.

## 2. Tag

The subject becomes the release title and the body the notes, exactly as written. See `git cat-file -p $LAST` for the
style.

- Title: `v0.3.0 — monsters in the world`.
- One bullet for each thing a DM or player will notice, most important first, opening with a bold phrase. No PR
  numbers, class names or internal work.
- End with who must update, or that players on the last version can still join.

Write the notes to a file, then:

```bash
TAG=v0.3.1; SHA=$(git rev-parse origin/main)
git -c user.name=ruminabottle -c user.email=271326562+ruminabottle@users.noreply.github.com \
  tag -a $TAG $SHA --cleanup=verbatim -F notes.txt
git cat-file -p $TAG                        # last look: tagger, commit and notes
git push origin refs/tags/$TAG
```

The identity is set because the repository is public and a machine without one signs the tag with its owner's real
name.

## 3. Watch and confirm

```bash
RUN=$(gh run list --workflow release.yml --branch $TAG -L 1 --json databaseId -q '.[0].databaseId')  # retry if empty
gh run watch $RUN --exit-status --interval 15
git fetch origin; git show origin/main:repo.json | grep -E 'AssemblyVersion|DownloadLink'
gh release view $TAG --json isPrerelease,assets -q '.isPrerelease, .assets[].name'          # true, latest.zip
curl -sSL -o latest.zip https://github.com/ruminabottle/dungeonmasterxiv/releases/download/$TAG/latest.zip
unzip -p latest.zip DungeonMasterXIV.json | grep AssemblyVersion
git show $TAG:src/DungeonMasterXIV.Core/Net/ProtocolVersion.cs > ProtocolVersion.cs   # not the checkout's, which may be old
bash tools/relay-handshake.sh wss://relay.ruminabottle.com/session ProtocolVersion.cs
```

It is released only when all of these agree. Give the owner the link, and say what is still untried in game. The
update can take 5 minutes to appear in Dalamud.

## When something fails

Read the log first: `gh run view $RUN --log-failed`. Then see what is published, with the `gh release view` and
`repo.json` commands above, and whether the relay answers, with the handshake. There, status 000 is no answer, and
426 is a relay on another protocol version.

| What | Do |
|---|---|
| `check` | Nothing shipped. Fix it in a PR and release the next patch version. |
| `deploy-relay`: could not reach the VM | `gh run rerun $RUN --failed` once. Still failing: only the owner can reach the VM (`deploy/README.md`). |
| `deploy-relay`: "did not answer on 443" | The new relay does not start. Put the old one back, below, then fix it in a PR. |
| `verify-relay` | `gh run rerun $RUN --failed` only repeats the check. If the relay is down, `gh run rerun $RUN` deploys it again. |
| `publish` | The relay is already updated. `gh run rerun $RUN --failed` is safe and does not restart it. |
| Mistake in the notes | `gh release edit $TAG --notes-file notes.txt`. Leave the tag alone. |
| Bad version already published | Fix it and release the next patch version. |

**To put the old relay back, or restart the relay,** deploy the version that is published now, which `$LAST` finds:

```bash
gh workflow run release.yml -f tag=$LAST -f dry_run=false    # ends live sessions; the default is a dry run
gh run list --workflow release.yml --event workflow_dispatch -L 1 --json databaseId,createdAt   # UTC
```

The new run takes a few seconds to appear, and until then this shows an older one: check `createdAt`. Watch it to the
end, then do the handshake with `$LAST`'s protocol version before saying that the relay is back.

Never dispatch a version older than the published one: it would also turn `repo.json` back to it. If the published
relay itself is bad, the owner can turn back the relay alone, on the VM.

Never move, delete or reuse a pushed tag, even one that published nothing. Pushing it again does no more than a rerun,
and moving it leaves two different builds with one version.
