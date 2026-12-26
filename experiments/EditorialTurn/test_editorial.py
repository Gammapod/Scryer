from dataclasses import FrozenInstanceError, asdict, replace
import json
from pathlib import Path
import subprocess
import sys
import unittest

from demo import demonstration, fixture
from editorial import (Answer, Cancellation, Edge, Graph, Key, Node, Policy,
                       RecoveryRequired, Runner, ScriptedAdapters, Selection,
                       SyntheticCatalog, STAGES)
import editorial


def script(sufficient=True, interpretation=True, follow_up=False, hypothetical=False):
    return {"Augury": Selection(("e1",), follow_up, hypothetical),
            "Scry": Answer("Accepted synthetic answer.", ("e1",), sufficient, interpretation),
            "Apocrypha": Answer("Invented illustrative scene.", ("e1",)),
            "Speculate": Answer("Explicitly hypothetical explanation.", ("e1",))}


def stage(packet, name):
    return next(s for s in packet.stages if s.name == name)


class EditorialChecks(unittest.TestCase):
    def test_operational_failure_types_stop_generation_without_insufficiency(self):
        for kind, reason in (("ProviderFailure", "provider_failure"),
                             ("SafetyFailure", "safety_failure")):
            with self.subTest(kind=kind):
                s = script(True, True, True)
                s["Apocrypha"] = getattr(editorial, kind)("private diagnostic")
                r = Runner(fixture(), ScriptedAdapters((s,)))
                p = r.run("first")
                self.assertEqual(reason, stage(p, "Apocrypha").reason)
                self.assertEqual("partial", p.status)
                self.assertIs(p.sufficient, True)
                self.assertEqual(("Scry",), tuple(x.mode for x in p.responses))
                self.assertEqual("upstream_failure", stage(p, "Speculate").reason)
                self.assertEqual(["Augury", "Scry", "Apocrypha"],
                                 [c[1] for c in r.adapters.calls])
                self.assertNotIn("private diagnostic", json.dumps(asdict(p)))

    def test_apocrypha_permission_does_not_block_factual_or_oracle_use(self):
        c = fixture()
        c.search["ineligible"] = (Key(c.package, "c", "s1"),)
        p = Runner(c, ScriptedAdapters((script(),))).run("ineligible")
        self.assertEqual("succeeded", stage(p, "Scry").status)
        self.assertEqual("skipped", stage(p, "Apocrypha").status)
        self.assertEqual(["a"], [s.article.article for s in p.suggestions])

    def test_oracle_top_five_bound(self):
        c = fixture()
        root = Key(c.package, "a")
        extras = tuple(Node(Key(c.package, f"extra{i}"), f"Extra {i}") for i in range(8))
        c.graph = Graph(c.graph.nodes + extras, c.graph.edges + tuple(
            Edge(root, "related", n.key, "fixture:extra") for n in extras))
        p = Runner(c, ScriptedAdapters((script(),))).run("first")
        self.assertEqual(["b", "c", "d", "extra0", "extra1"],
                         [s.article.article for s in p.suggestions])

    def test_fixed_order_skips_and_empty_evidence(self):
        r = Runner(fixture(), ScriptedAdapters(({},)))
        p = r.run("empty")
        self.assertEqual(STAGES, tuple(s.name for s in p.stages))
        self.assertEqual(["succeeded", *["skipped"] * 5], [s.status for s in p.stages])
        self.assertEqual("no_offers", stage(p, "Augury").reason)
        self.assertEqual("no_research_graph", stage(p, "Oracle").reason)
        self.assertEqual("completed", p.status)
        self.assertEqual([], r.adapters.calls)
        self.assertEqual([], r.catalog.reads)

    def test_unknown_is_not_false_and_skipped_has_no_assessment(self):
        r = Runner(fixture(), ScriptedAdapters((script(None, None), {})))
        p = r.run("first")
        self.assertIsNone(p.sufficient)
        self.assertIsNone(p.effective_sufficiency)
        self.assertEqual("no_positive_speculation_signal", stage(p, "Speculate").reason)
        p = r.run("empty")
        self.assertIsNone(p.sufficient)
        self.assertIs(p.effective_sufficiency, False)
        self.assertIsNone(p.follow_up)
        self.assertIsNone(p.interpretation)

    def test_deterministic_speculation_table(self):
        for sufficient, interpretation, follow, hypothetical, expected in (
            (False, True, None, None, "insufficient_interpretable"),
            (False, None, False, False, "no_positive_speculation_signal"),
            (None, False, False, True, "hypothetical_preference"),
            (True, False, True, False, "follow_up_preference"),
            (True, True, False, False, "no_positive_speculation_signal"),
        ):
            with self.subTest(expected=expected):
                r = Runner(fixture(), ScriptedAdapters((
                    script(sufficient, interpretation, follow, hypothetical),)))
                p = r.run("first")
                self.assertEqual(expected, stage(p, "Speculate").reason)
        r = Runner(fixture(), ScriptedAdapters((script(True, True, True, True),)),
                   Policy(prefer_follow_up=False, prefer_hypothetical=False))
        self.assertEqual("skipped", stage(r.run("first"), "Speculate").status)

    def test_invalid_selection_and_judgments_fail_closed(self):
        for invalid in (Selection(("invented",)), Selection(("e1", "e1")),
                        Selection(("e1",), "true"), Selection(("e1",), 1)):
            r = Runner(fixture(), ScriptedAdapters(({"Augury": invalid},)))
            p = r.run("first")
            self.assertEqual("invalid_proposal", stage(p, "Augury").reason)
            self.assertEqual((), p.selected)
            self.assertEqual((), p.responses)
            self.assertEqual(["Augury"], [c[1] for c in r.adapters.calls])
        s = script()
        s["Scry"] = Answer("Invalid typed judgment.", ("e1",), "true", False)
        r = Runner(fixture(), ScriptedAdapters((s,)))
        self.assertEqual("invalid_proposal", stage(r.run("first"), "Scry").reason)

    def test_invalid_responses_never_enter_chat(self):
        for answer in (Answer(""), Answer("x" * 1001),
                       Answer("Unsafe\x1btext"), Answer("Invented citation.", ("e99",)),
                       Answer("Duplicate citation.", ("e1", "e1"))):
            s = script()
            s["Scry"] = answer
            r = Runner(fixture(), ScriptedAdapters((s,)))
            p = r.run("first")
            self.assertEqual("invalid_proposal", stage(p, "Scry").reason)
            self.assertEqual((), r.chat()[0].responses)
            self.assertTrue(p.direct.nodes)  # Validated selection survives.

    def test_exact_source_copy_rejected(self):
        c, s = fixture(), script()
        s["Scry"] = Answer(next(iter(c.bodies.values())), ("e1",), True, True)
        p = Runner(c, ScriptedAdapters((s,))).run("first")
        self.assertEqual("invalid_proposal", stage(p, "Scry").reason)

    def test_accepted_output_survives_failure_and_next_turn(self):
        r = demonstration()
        p = r.packets[2]
        self.assertEqual("partial", p.status)
        self.assertEqual(("Scry",), tuple(x.mode for x in p.responses))
        self.assertEqual("adapter_failure", stage(p, "Apocrypha").reason)
        self.assertEqual("upstream_failure", stage(p, "Speculate").reason)
        self.assertEqual("succeeded", stage(p, "Oracle").status)
        self.assertNotIn("private scripted diagnostic", json.dumps(asdict(p)))
        self.assertEqual("completed", r.packets[3].status)

    def test_cancellation_discards_late_output_and_preserves_accepted(self):
        token, s = Cancellation(), script(True, True, True)

        def cancel(request):
            token.cancelled = True
            return Answer("Late creative response.", ("e1",))

        s["Apocrypha"] = cancel
        r = Runner(fixture(), ScriptedAdapters((s, {})))
        p = r.run("first", token)
        self.assertEqual("cancelled", p.status)
        self.assertEqual(("Scry",), tuple(x.mode for x in p.responses))
        self.assertEqual("cancelled", stage(p, "Apocrypha").status)
        self.assertEqual("cancelled", stage(p, "Oracle").status)
        self.assertEqual("completed", r.run("empty").status)
        token = Cancellation()
        token.cancelled = True
        r = Runner(fixture(), ScriptedAdapters(({},)))
        self.assertTrue(all(s.status == "cancelled" for s in r.run("first", token).stages))
        self.assertEqual([], r.adapters.calls)

    def test_recovery_latches_and_blocks_follow_on_and_later_calls(self):
        s = script(True, True, True)
        s["Apocrypha"] = RecoveryRequired("private failure")
        r = Runner(fixture(), ScriptedAdapters((s, script())))
        first = r.run("first")
        count = len(r.adapters.calls)
        second = r.run("first")
        self.assertEqual("partial", first.status)
        self.assertEqual("failed", second.status)
        self.assertEqual(count, len(r.adapters.calls))
        self.assertEqual("recovery_required", stage(first, "Speculate").reason)
        self.assertTrue(all(stage(second, name).reason == "recovery_required"
                            for name in ("Augury", "Scry", "Apocrypha", "Speculate")))

    def test_packet_snapshots_are_immutable_and_running_is_authoritative(self):
        observed = []
        s = script()
        r = Runner(fixture(), ScriptedAdapters((s, {})))

        def inspect(request):
            observed.append(r.packets[-1])
            self.assertEqual("running", stage(r.packets[-1], "Scry").status)
            self.assertEqual((1,), tuple(p.turn for p in r.recent()))
            return Answer("Accepted after observing packet.", ("e1",), False, False)

        r.adapters.scripts[0]["Scry"] = inspect
        terminal = r.run("first")
        r.run("empty")
        self.assertEqual("running", observed[0].status)
        self.assertEqual((), observed[0].responses)
        self.assertIs(terminal, r.packets[0])
        with self.assertRaises(FrozenInstanceError):
            terminal.query = "changed"

    def test_exact_recent_window_includes_current_and_keeps_terminal_packets(self):
        r = Runner(fixture(), ScriptedAdapters(tuple({} for _ in range(12))))
        for _ in range(12):
            r.run("empty")
        self.assertEqual(list(range(3, 13)), [p.turn for p in r.recent()])
        self.assertEqual(list(range(3, 13)), [c.turn for c in r.chat()])
        self.assertEqual(12, len(r.packets))
        r = Runner(fixture(), ScriptedAdapters((script(), {}, {})), Policy(recent=2))
        r.run("first")
        r.run("empty")
        self.assertTrue(r.research().graph.nodes)
        r.run("empty")
        self.assertEqual(Graph(), r.research().graph)

    def test_chat_prefix_and_direct_only_research(self):
        r = demonstration()
        second = r.packets[1]
        projection = next(p for p in second.projections if p.stage == "Speculate")
        self.assertEqual([1], [c.turn for c in projection.request.history])
        self.assertEqual(("Scry",), tuple(x.mode for x in projection.request.response_prefix))
        self.assertEqual({"a", "b"}, {e.source.article for e in projection.evidence})
        text = json.dumps(projection.request.evidence)
        self.assertNotIn("Hypothesis only", text)
        self.assertNotIn("Fictional illustration", text)
        research = r.research()
        roles = dict(research.provenance)
        key = Key("synthetic-v1", "b", "s1")
        self.assertIn((1, "adjacent"), roles[key])
        self.assertIn((2, "direct"), roles[key])
        self.assertEqual(1, sum(n.key == key for n in research.graph.nodes))
        self.assertTrue(research.edge_provenance)
        request_json = json.dumps(asdict(projection.request))
        for excluded in ("synthetic-v1", "fixture:authored", "apocrypha_allowed", "sources"):
            self.assertNotIn(excluded, request_json)

    def test_selection_from_failed_composition_remains_research_explicitly(self):
        s = script()
        s["Scry"] = RuntimeError("private")
        r = Runner(fixture(), ScriptedAdapters((s, script(False, True))))
        r.run("first")
        p = r.run("follow-up")
        projection = next(x for x in p.projections if x.stage == "Speculate")
        self.assertEqual({"a", "b"}, {e.source.article for e in projection.evidence})
        self.assertEqual((), projection.request.history[0].responses)

    def test_explicit_true_only_filters_before_connectivity_and_reads(self):
        for marker in (None, False, "true", 1, [], {"value": True}):
            c = fixture()
            c.graph = Graph(tuple(replace(n, apocrypha_allowed=marker)
                                  if n.key.article == "b" else n for n in c.graph.nodes),
                            c.graph.edges)
            r = Runner(c, ScriptedAdapters((script(),)))
            p = r.run("first")
            self.assertEqual("eligible_connectivity_below_threshold", stage(p, "Apocrypha").reason)
            self.assertEqual({"a"}, {k.article for k in c.reads})
        r = Runner(fixture(), ScriptedAdapters((script(),)))
        p = r.run("first")
        projection = next(x for x in p.projections if x.stage == "Apocrypha")
        self.assertEqual({"a", "b"}, {e.source.article for e in projection.evidence})
        self.assertEqual("succeeded", stage(p, "Apocrypha").status)

    def test_graph_filter_removes_incident_and_ineligible_provenance_edges(self):
        c = fixture()
        a, b, hidden = (Key(c.package, x) for x in ("a", "b", "c"))
        graph = Graph(c.graph.nodes, c.graph.edges + (
            Edge(a, "sourced_elsewhere", b, "fixture:source", (hidden,)),))
        filtered = graph.filter(lambda n: n.key.article != "c")
        keys = {n.key for n in filtered.nodes}
        self.assertTrue(all({e.subject, e.object, *e.sources} <= keys for e in filtered.edges))
        self.assertFalse(any(e.kind == "sourced_elsewhere" for e in filtered.edges))
        self.assertTrue(any(e.kind == "associated" and e.subject == a and e.object == b
                            and e.origin == "fixture:authored" for e in filtered.edges))
        self.assertFalse(any(e.kind != "membership" and
                             (e.subject.section or e.object.section) for e in filtered.edges))

    def test_invisible_nodes_never_offered_or_read(self):
        c = fixture()
        c.graph = Graph(tuple(replace(n, visible=False) if n.key.article == "a" else n
                              for n in c.graph.nodes), c.graph.edges)
        r = Runner(c, ScriptedAdapters(({},)))
        p = r.run("first")
        self.assertEqual((), p.offers)
        self.assertEqual([], c.reads)
        self.assertEqual([], r.adapters.calls)

    def test_projection_bounds_omissions_and_missing_sources(self):
        c = fixture()
        c.bodies = {k: v * 20 for k, v in c.bodies.items()}
        r = Runner(c, ScriptedAdapters((script(),)), Policy(max_body=12, max_items=1))
        p = r.run("first")
        self.assertTrue(all(len(e.text) <= 12 and e.truncated
                            for pr in p.projections for e in pr.evidence))
        apo = next(pr for pr in p.projections if pr.stage == "Apocrypha")
        self.assertEqual(1, len(apo.omitted))
        self.assertEqual("eligible_bodies_do_not_fit", stage(p, "Apocrypha").reason)
        self.assertEqual({"a"}, {k.article for k in c.reads})
        c = fixture()
        del c.bodies[Key(c.package, "b", "s1")]
        p = Runner(c, ScriptedAdapters((script(),))).run("first")
        self.assertEqual("unresolved_source", stage(p, "Apocrypha").reason)
        self.assertEqual(("Scry",), tuple(x.mode for x in p.responses))
        c = fixture()
        c.search["first"] = (Key("stale-package", "a", "s1"),)
        r = Runner(c, ScriptedAdapters(({},)))
        self.assertEqual("unresolved_source", stage(r.run("first"), "Dowsing").reason)
        self.assertEqual([], r.adapters.calls)

    def test_aggregate_context_budget_stops_before_call(self):
        r = Runner(fixture(), ScriptedAdapters((script(),)), Policy(max_context=4))
        p = r.run("first")
        self.assertEqual("context_budget", stage(p, "Augury").reason)
        self.assertEqual([], r.adapters.calls)
        self.assertEqual([], r.catalog.reads)
        r = demonstration()
        for p in r.packets:
            for pr in p.projections:
                req = pr.request
                count = (len(req.query) + sum(len(c.query) + sum(len(x.mode) + len(x.text) + sum(map(len, x.citations))
                         for x in c.responses) for c in req.history) +
                         sum(len(x.mode) + len(x.text) + sum(map(len, x.citations)) for x in req.response_prefix) +
                         sum(sum(map(len, e)) for e in req.evidence))
                self.assertLessEqual(count, p.policy.max_context)

    def test_oracle_deduplicates_articles_parallel_edges_and_stable_ties(self):
        c = fixture()
        c.graph = Graph(c.graph.nodes, c.graph.edges + (c.graph.edges[-3],))
        r = Runner(c, ScriptedAdapters((script(),)))
        p = r.run("first")
        self.assertEqual(["b", "c", "d"], [s.article.article for s in p.suggestions])
        self.assertTrue(all(s.connected_core == 1 and s.inverse_degree == "1/3"
                            for s in p.suggestions))
        self.assertFalse(any(name == "Oracle" for _, name, _ in r.adapters.calls))
        c.graph = Graph(tuple(reversed(c.graph.nodes)), tuple(reversed(c.graph.edges)))
        p2 = Runner(c, ScriptedAdapters((script(),))).run("first")
        self.assertEqual(p.suggestions, p2.suggestions)

    def test_oracle_inverse_degree_uses_full_eligible_graph_and_distinct_core(self):
        package = "synthetic-rank"
        key = lambda a, s="": Key(package, a, s)
        articles = "abxyzw"
        nodes = tuple(n for a in articles for n in (
            Node(key(a), a), Node(key(a, "s1"), a, "section")))
        edges = tuple(Edge(key(a), "membership", key(a, "s1"), "member") for a in articles)
        edges += tuple(Edge(key(a), "related", key(b), "authored") for a, b in
                       (("a", "x"), ("a", "y"), ("a", "z"), ("b", "x"), ("b", "w")))
        c = SyntheticCatalog(package, Graph(nodes, edges),
                             {key(a, "s1"): f"Body of synthetic article {a}." for a in articles},
                             {"both": (key("a", "s1"), key("b", "s1"))})
        s = script(False, False)
        s["Augury"] = Selection(("e1", "e2"))
        p = Runner(c, ScriptedAdapters((s,))).run("both")
        self.assertEqual(["x", "w", "y", "z"], [s.article.article for s in p.suggestions])
        self.assertEqual(["5/6", "1/2", "1/3", "1/3"], [s.inverse_degree for s in p.suggestions])
        self.assertEqual(2, p.suggestions[0].connected_core)

    def test_catalog_rejects_ambiguous_identity_and_semantic_section_edges(self):
        c = fixture()
        for graph in (Graph(c.graph.nodes + (c.graph.nodes[0],), c.graph.edges),
                      Graph(c.graph.nodes, c.graph.edges + (
                          Edge(Key(c.package, "a", "s1"), "related", Key(c.package, "b"),
                               "invalid"),))):
            with self.assertRaises(ValueError):
                SyntheticCatalog(c.package, graph, c.bodies, c.search)

    def test_demo_process_is_repeatable_and_rejects_external_inputs(self):
        demo = str(Path(__file__).with_name("demo.py"))
        first = subprocess.run([sys.executable, "-B", demo, "--json"], capture_output=True, text=True)
        second = subprocess.run([sys.executable, "-B", demo, "--json"], capture_output=True, text=True)
        self.assertEqual(0, first.returncode, first.stderr)
        self.assertEqual(first.stdout, second.stdout)
        data = json.loads(first.stdout)
        self.assertEqual(4, len(data["packets"]))
        self.assertEqual("partial", data["packets"][2]["status"])
        rejected = subprocess.run([sys.executable, "-B", demo, "--vault", "anything"],
                                  capture_output=True, text=True)
        self.assertEqual(2, rejected.returncode)
        self.assertEqual("", rejected.stdout)


if __name__ == "__main__":
    unittest.main()
