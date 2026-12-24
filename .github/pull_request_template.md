## Summary

- 

## Related issue

Related to #

<!-- Issue must be on project board #3: https://github.com/users/Unthred/projects/3 -->
<!-- Use Closes #N only when merge is authorized and the issue should close. -->

## Test plan

- [ ] `dotnet build BuildMonitor.slnx`
- [ ] `dotnet test src/BuildMonitor.Tests/BuildMonitor.Tests.csproj`
- [ ] `scripts/ci/run-checks.sh` on Tower: commit, result
- [ ] No new compiler warnings in files this PR changes
