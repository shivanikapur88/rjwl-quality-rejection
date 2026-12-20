// R73 (Astra R72 M2): the register names the request it refused (RegisterController.WithRequest): a refusal of a decision carries
// request { action: 'decision', submissionId, version, decision }, and of GET submissions/{id} request { action: 'read', submissionId }.
// The loopback mocks add that echo to a coded 4xx answer as the register would, unless the answer says noEcho (a gateway's answer, or
// a check that wants none) or brings its own `request`. Synthetic only.
'use strict';
const echoed = (a, request) => a && a !== 'abort' && !a.then && !a.noEcho && a.json && typeof a.json.code === 'string' && (a.status || 200) >= 400 && a.json.request === undefined
  ? { ...a, json: { ...a.json, request } } : a;
const decisionOf = call => ({ action: 'decision', submissionId: call.id, version: call.body.version, decision: call.body.decision });
const readOf = id => ({ action: 'read', submissionId: id });
module.exports = { echoed, decisionOf, readOf };
