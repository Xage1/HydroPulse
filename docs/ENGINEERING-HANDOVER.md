# Engineering handover — 2026-12-12

Baseline: aa52733c428d82588d596752db82fdb3a715b4ba on domain-engine.
Owner-reported Windows Release build: six projects, 103 passed, zero failed/skipped.
This is software regression evidence, not experimental validation.

## Validation sequence
1. Establish independent CI on unchanged net9.0 before upgrading. Workflow commit d7a056a62c4c2e7670b5c1837e63928ea2533830. SDK patch floats for this transitional baseline; capture dotnet --info. Pin SDK and dependency lock files after verifying the LTS migration.
2. Review direct/transitive NuGet advisories and migrate SDK, target frameworks, EF/Npgsql compatibility and container images together. Do not change physical assumptions in the migration.
3. Test hourly and annual hydrogen mass balance: opening inventory + production = delivery + losses + venting + closing inventory (kg). Define energy boundary and verify electrical inputs and outputs (kWh). Separate numerical tolerances from physical uncertainty.
4. Compare storage inventory reset and continuous inventory cases before proposing a default change.
5. Establish traceable cost and resource assumptions, then carbon accounting and battery models.

## Provisional assumptions requiring review
| Item | Current status | Evidence required |
| --- | --- | --- |
| Storage CAPEX 600 USD/kg capacity | illustrative, not validated | pressure, scale, installed-cost boundary, currency year and primary source |
| Annual storage reset | existing model convention | compare continuous and cyclic boundary conditions |
| Turkana wind scaling | calibrated scenario, not measured site series | measurement height, location, period and uncertainty |
| Grid carbon intensity | not yet modeled | location/time resolution and accounting boundary |

Do not treat these values as commercial quotes or certification evidence. Preserve current defaults until changes are justified and approved.

## Research protocol (provisional)
Record commit, SDK, dependency versions, dataset provenance/checksum, time zone, units, missing-data policy, parameter set, random seed if applicable, and output hashes for each experiment. Separate calibration and independent validation datasets. Report error metrics and uncertainty, including failed cases. Candidate research question: how do storage and temporal matching affect cost and firm hydrogen delivery in Kenyan renewable systems? Novelty is not established; literature review and owner approval are required.

## Governance
Use dedicated branches and reviewable PRs; no force pushes or main merges without approval. No spending or production deployment. CI evidence must be observed, not inferred from a workflow file. Major scientific assumptions and thesis scope remain with Kenneth.
