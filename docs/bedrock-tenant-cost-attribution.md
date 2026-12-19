# Per-tenant Amazon Bedrock cost attribution

We call Amazon Bedrock through the **Converse API** from a multi-tenant backend (separate database per tenant,
1000+ tenants and growing). We want a **tenant-wise AI billing metric** without keeping our own token-price table
in a database, because model prices change.

**The idea:** let AWS do the pricing. Attribute the *billed dollars* to tenants through AWS billing data
(Cost Explorer / CUR 2.0), not by multiplying tokens by prices we maintain ourselves.

> Status: proposal / design notes. Behaviour of the session-tag path should be verified with a small test
> (see [Verification](#verification-before-rollout)) before rollout.

## Options AWS offers

| Mechanism | Attribution unit | Data you get | Where it shows up | Works with Converse |
|---|---|---|---|---|
| Application inference profile + cost allocation tags | A profile resource (tagged `tenantId=...`) | Billed dollars | Cost Explorer, CUR 2.0 (aggregated per usage type per day) | Yes: pass the profile ARN as `modelId` |
| IAM principal cost allocation (April 2026) | The IAM user/role (and its tags) that made the call | Billed dollars | Cost Explorer, CUR 2.0 (`line_item_iam_principal`, `iamPrincipal/*` tags) | Yes, no API change |
| Per-request metadata (`requestMetadata`) | Key-value pairs on each request | Token counts (you convert to cost) | Model invocation logs only | Yes (`Converse`, `ConverseStream`) |

### Option A: application inference profile per tenant

1. Create an application inference profile per tenant per model and tag it `tenantId=<id>`.
2. Activate `tenantId` as a cost allocation tag in Billing.
3. Use the profile ARN instead of the model ID in the Converse call.

Pros: simple call-site change, per-profile CloudWatch metrics.

Cons at our scale:

- Profiles are **model-specific**, so the resource count is tenants x models, and a new model means creating them all again.
- Creating, updating and deleting profiles at scale, naming conflicts, Region replication and IAM policy updates all add
  operational work.
- AWS's own multi-tenant guidance recommends `requestMetadata`-based tracking once tenant counts get large.
- The account/Region quota for application inference profiles must be checked in **Service Quotas -> Amazon Bedrock**
  (we have not confirmed the number).

### Option B: IAM principal attribution with a tenant session tag (recommended)

No per-tenant AWS resources. The backend identifies the tenant on each call through the IAM identity it uses.

1. After resolving the tenant for a request, call `sts:AssumeRole` on one shared Bedrock role and pass
   **session tags** such as `tenantId=<id>`.
2. Call Bedrock Converse with the temporary credentials from step 1.
3. Cache the credentials per tenant until shortly before they expire, so STS is not called on every request.
4. In Billing, activate the tag as a cost allocation tag. In Data Exports, create a **CUR 2.0** export and select
   **"Include caller identity (IAM principal) allocation data"**.
5. Report on spend from CUR 2.0 with Athena (a tenant x model x day query), not from the Cost Explorer UI.

Notes:

- Without per-tenant identities, all traffic is attributed to the backend's single role.
- The tags appear in CUR 2.0 with an `iamPrincipal/` prefix, for example `iamPrincipal/tenantId`.
- Avoid high-cardinality tag values (session IDs, timestamps). A bounded tenant ID is fine.
- Tags can take 24-48 hours to appear after activation.

### Option C: `requestMetadata` as a cross-check and for per-feature detail

Add `requestMetadata` to every Converse call, for example `{ "tenantId": "...", "feature": "smart-search" }`, and
turn on model invocation logging.

- It gives per-request token counts per tenant and per feature.
- It is **not** the billing source of truth, because the logs hold tokens, not dollars.
- To avoid a price table, split the actual billed cost from CUR by token share: for each model and day, take the real
  CUR cost and divide it across tenants by their share of that day's tokens. Do input and output tokens separately if
  precision matters, since they are priced differently.

## Recommendation

1. **Primary billing metric:** Option B. A shared role plus a `tenantId` session tag, reported from CUR 2.0 through Athena.
2. **Cross-check and feature breakdown:** Option C. `requestMetadata` with `tenantId` and `feature`, plus invocation logging.
3. **Optional:** a few coarse application inference profiles (for example per plan tier or product) if CloudWatch
   metrics or simple Cost Explorer views are wanted. Not for per-tenant billing.

## Sketch of the call path

```text
request -> resolve tenant (existing per-tenant DB lookup)
        -> get cached STS credentials for tenant, or AssumeRole(role, SessionTags: tenantId=<id>)
        -> bedrock-runtime Converse(modelId, messages, requestMetadata: { tenantId, feature })
        -> CUR 2.0 (daily) -> Athena query -> tenant cost report
```

## Limits to be aware of

- AWS billing data is **daily and delayed** (tags up to 24-48 h, CUR delivery lag). It cannot drive real-time dashboards or
  hard per-tenant caps.
- For live usage views or throttling, read the token counts from the `usage` field in the Converse response or from
  CloudWatch. Use them for dashboards only, not for pricing.
- Session-tag attribution only covers calls that go through the per-tenant assumed role. Any code path that calls Bedrock
  with the default role is attributed to that role, not to a tenant.

## Verification before rollout

1. Create a test role with a trust policy that allows `sts:TagSession`.
2. Assume it with `tenantId=test-a` and `tenantId=test-b`, and make a few Converse calls with each.
3. Activate the `tenantId` tag, enable IAM principal data in a CUR 2.0 export, and wait 24-48 hours.
4. Confirm `line_item_iam_principal` and `iamPrincipal/tenantId` split the two tenants in the CUR data.
5. Check the service quotas that apply to our account before choosing any per-tenant resource approach.

## References

- Application inference profiles: https://docs.aws.amazon.com/bedrock/latest/userguide/cost-mgmt-application-inference-profiles.html
- Multi-tenant cost management with application inference profiles: https://aws.amazon.com/blogs/machine-learning/manage-multi-tenant-amazon-bedrock-costs-using-application-inference-profiles/
- Cost tracking for multi-tenant inference (request metadata approach): https://aws.amazon.com/blogs/machine-learning/cost-tracking-multi-tenant-model-inference-on-amazon-bedrock
- IAM principal cost allocation announcement (Apr 2026): https://aws.amazon.com/about-aws/whats-new/2026/04/bedrock-iam-cost-allocation
- Using IAM principal for cost allocation: https://docs.aws.amazon.com/awsaccountbilling/latest/aboutv2/iam-principal-cost-allocation.html
- Bedrock cost management overview and FAQ: https://docs.aws.amazon.com/bedrock/latest/userguide/cost-mgmt-faq.html
