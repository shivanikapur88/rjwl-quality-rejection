# R136 | Synthetic checks only

No schema change. The register and assistance remain disabled, with two approvals. Continue current sheets and DPR. Do not deploy, start parallel operation or use live data.

## Operator checks

Use only the disposable test server with the synthetic floor. Confirm a tagged HOLD, cancel the preparation once, then prepare it again. Check the machine, model and confirmed cavity, select the rejection details and save one wheel. Check the stored booking and the duplicate refusal. If the confirmation, station or attendance changed, leave the new form unopened and check the current shift and Alerts.

For a running reading, check the server shift end. Filling in the count and submitting it are separate actions. Check the extra confirmation before saving. The preview checks for an existing production entry and the server checks again at submission. A count needs correction or authorised review if the shift total changes. Never add two counts automatically.

On handover, review the expired numbers from this and earlier shifts. They stay on the tablet after close. Check Start and This tablet. No removal authority is implied.

## Synthetic bridge access

Use a dedicated writer account and a dedicated preview readers group containing only the writer and the API identity. On POSIX the writer must belong to that group so it can preserve the group on replacement. The writer owns the folder. Grant readers traverse only on the folder and each necessary parent, with no directory listing or write permission. For example, use mode 0710 on the publication folder with the readers group. Before enabling a test reader, initialise preview.json to [] under the writer, set its group to the readers group and its mode to 0640. The initial writer defaults to 0600. Replacement preserves the group and the group read bit. Test access under the reader identity before and after a publish and a refused export.

Keep the SQLite journal, sidecars, snapshots, mappings, source files and HTML review pages private to the writer. Use a private umask and no inherited group read on these files. Do not expose the folder through the web server. A closed comparison uses the ending shift and only approved quantities. It never supplies a live suggestion. A reading well before the end may be incomplete.

Windows and IIS are untested. POSIX mode preservation does not establish Windows ACLs. In a disposable rehearsal grant the writer modify rights and the API identity traversal and read of preview.json only. Verify effective permissions after every file replacement. Do not grant inherited read across the folder. If replacement loses those rights, keep assistance disabled.

## Evidence limits

Only simulated feeds, touch and pen events are tested. No live machine mapping, physical die identity or hardware confirmation is implied. Maintain existing rules for casting fields, machine choice, the two-day queue limit, dual approval and outstanding model–cavity pairs. The plant must decide source authority, counter basis, allocation changes, shift cutoffs, reset clearance, offline disputes and approval roles.
