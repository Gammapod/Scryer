"""Disposable, offline packet-owned experiment. No application/provider imports."""
from dataclasses import dataclass, replace
from fractions import Fraction
import unicodedata

STAGES = ("Dowsing", "Augury", "Scry", "Apocrypha", "Speculate", "Oracle")
MODEL_STAGES = frozenset(STAGES[1:5])


@dataclass(frozen=True, order=True)
class Key:
    package: str
    article: str
    section: str = ""  # Empty means article, never a section heading.


@dataclass(frozen=True)
class Node:
    key: Key
    title: str
    heading: str = ""
    visible: bool = True
    apocrypha_allowed: object = None  # Synthetic decoded metadata; strict bool.

    def __post_init__(self):
        # Retain missing/false/invalid distinctions without mutable metadata in packets.
        if self.apocrypha_allowed is not None and type(self.apocrypha_allowed) is not bool:
            object.__setattr__(self, "apocrypha_allowed", "invalid")


@dataclass(frozen=True)
class Edge:
    subject: Key
    kind: str
    object: Key
    origin: str
    sources: tuple[Key, ...] = ()


@dataclass(frozen=True)
class Graph:
    nodes: tuple[Node, ...] = ()
    edges: tuple[Edge, ...] = ()

    def filter(self, eligible):
        nodes = tuple(n for n in self.nodes if eligible(n))
        keys = {n.key for n in nodes}
        # A surviving edge must not carry provenance pointing to removed nodes.
        edges = tuple(e for e in self.edges if
                      {e.subject, e.object, *e.sources} <= keys)
        return Graph(nodes, edges)

    def subset(self, keys):
        return self.filter(lambda n: n.key in keys)


@dataclass(frozen=True)
class Policy:
    version: str = "synthetic-v1-provisional"
    recent: int = 10
    max_selected: int = 3
    max_items: int = 8
    max_body: int = 1000
    max_context: int = 8000
    max_response: int = 1000
    max_query: int = 500
    # Provisional connectivity rule: at least this many eligible adjacent articles.
    min_adjacent: int = 1
    oracle_limit: int = 5
    prefer_follow_up: bool = True
    prefer_hypothetical: bool = True

    def __post_init__(self):
        for name in ("recent", "max_selected", "max_items", "max_body",
                     "max_context", "max_response", "max_query", "min_adjacent",
                     "oracle_limit"):
            if type(getattr(self, name)) is not int or getattr(self, name) < 1:
                raise ValueError("invalid policy bound")
        if self.oracle_limit > 5:
            raise ValueError("oracle bound exceeds five")


@dataclass(frozen=True)
class Stage:
    name: str
    status: str = "pending"
    reason: str = "awaiting_stage"


@dataclass(frozen=True)
class Selection:
    handles: tuple[str, ...]
    follow_up: bool | None = None
    hypothetical: bool | None = None


@dataclass(frozen=True)
class Answer:
    text: str
    citations: tuple[str, ...] = ()
    sufficient: bool | None = None
    interpretation: bool | None = None


@dataclass(frozen=True)
class Response:
    mode: str
    text: str
    citations: tuple[str, ...] = ()


@dataclass(frozen=True)
class Evidence:
    handle: str
    source: Key  # Local mapping, excluded from Request.
    title: str
    heading: str
    text: str
    truncated: bool


@dataclass(frozen=True)
class Chat:
    turn: int
    query: str
    responses: tuple[Response, ...]


@dataclass(frozen=True)
class Request:
    query: str
    history: tuple[Chat, ...]
    response_prefix: tuple[Response, ...]
    # Only opaque handles/title/heading/body; no graph, keys or metadata.
    evidence: tuple[tuple[str, str, str, str], ...]


@dataclass(frozen=True)
class Projection:
    stage: str
    request: Request
    evidence: tuple[Evidence, ...]
    omitted: tuple[Key, ...]


@dataclass(frozen=True)
class Suggestion:
    article: Key
    connected_core: int
    inverse_degree: str  # Exact rational, no floating-point tie drift.


@dataclass(frozen=True)
class Packet:
    turn: int
    query: str
    package: str
    policy: Policy
    schema: int = 1
    status: str = "running"
    stages: tuple[Stage, ...] = tuple(Stage(s) for s in STAGES)
    offers: tuple[Key, ...] = ()
    selected: tuple[Key, ...] = ()
    direct: Graph = Graph()
    adjacent: Graph = Graph()
    follow_up: bool | None = None
    hypothetical: bool | None = None
    sufficient: bool | None = None
    interpretation: bool | None = None
    responses: tuple[Response, ...] = ()
    projections: tuple[Projection, ...] = ()
    suggestions: tuple[Suggestion, ...] = ()

    @property
    def effective_sufficiency(self):
        scry = next(s for s in self.stages if s.name == "Scry")
        return False if scry.status == "skipped" else self.sufficient


@dataclass(frozen=True)
class Research:
    graph: Graph
    # Stable key -> all contributing (turn, role) pairs.
    provenance: tuple[tuple[Key, tuple[tuple[int, str], ...]], ...]
    edge_provenance: tuple[tuple[Edge, tuple[tuple[int, str], ...]], ...]
    direct_sections: tuple[Key, ...]


class InvalidProposal(Exception):
    pass


class MissingSource(Exception):
    pass


class BudgetExceeded(Exception):
    pass


class RecoveryRequired(Exception):
    pass


class ProviderFailure(Exception):
    """Scripted operational failure, never a judgment about evidence."""


class SafetyFailure(Exception):
    """Scripted safety stop; no unsafe output is accepted or echoed."""


class Cancelled(Exception):
    pass


class Cancellation:
    cancelled = False


def safe_text(value, maximum):
    return (type(value) is str and 0 < len(value.strip()) <= maximum and
            len(value) <= maximum and
            not any(unicodedata.category(c) in ("Cc", "Cf", "Cs", "Zl", "Zp")
                    and c not in "\n\t" for c in value))


def judgment(value):
    return value is None or type(value) is bool


class SyntheticCatalog:
    """Trusted fixture setup, not a package reader or authoring schema."""

    def __init__(self, package, graph, bodies, search):
        self.package = package
        self.graph = graph
        self.bodies = dict(bodies)
        self.search = dict(search)
        self.reads = []
        keys = {n.key for n in graph.nodes}
        if len(keys) != len(graph.nodes) or any(k.package != package for k in keys):
            raise ValueError("duplicate or mismatched identity")
        for n in graph.nodes:
            if n.key.section and Key(package, n.key.article) not in keys:
                raise ValueError("missing article")
            if not safe_text(n.title, 256) or (n.heading and not safe_text(n.heading, 256)):
                raise ValueError("invalid source label")
            if n.key.section and not any(
                    e.kind == "membership" and e.subject == Key(package, n.key.article)
                    and e.object == n.key for e in graph.edges):
                raise ValueError("missing section membership")
        for e in graph.edges:
            if not {e.subject, e.object, *e.sources} <= keys:
                raise ValueError("unresolved edge")
            if e.kind == "membership":
                if (e.subject.section or not e.object.section or
                        e.subject.article != e.object.article):
                    raise ValueError("invalid membership")
            elif e.subject.section or e.object.section:
                raise ValueError("semantic edges must connect articles")

    def eligible_graph(self, apocrypha=False):
        # Section eligibility also requires its parent article.
        allowed = {n.key for n in self.graph.nodes if n.visible is True and
                   (not apocrypha or n.apocrypha_allowed is True)}
        return self.graph.filter(lambda n: n.key in allowed and
                                 Key(n.key.package, n.key.article) in allowed)

    def read(self, key):
        self.reads.append(key)
        if key.package != self.package or key not in self.bodies:
            raise MissingSource()
        return self.bodies[key]


class ScriptedAdapters:
    """Explicit test script. Missing stages fail; never fabricate a default answer."""

    def __init__(self, scripts):
        self.scripts = tuple(dict(s) for s in scripts)
        self.calls = []

    def invoke(self, turn, stage, request):
        self.calls.append((turn, stage, request))
        result = self.scripts[turn - 1][stage]
        if isinstance(result, Exception):
            raise result
        return result(request) if callable(result) else result


class Runner:
    def __init__(self, catalog, adapters, policy=Policy()):
        self.catalog, self.adapters, self.policy = catalog, adapters, policy
        self._packets = ()
        self.recovery_required = False
        self._busy = False

    @property
    def packets(self):
        return self._packets

    def recent(self):
        return self.packets[-self.policy.recent:]

    def chat(self):
        # Queries survive even without accepted responses.
        return tuple(Chat(p.turn, p.query, p.responses) for p in self.recent())

    def research(self):
        nodes, edges, roles, edge_roles, direct = {}, {}, {}, {}, set()
        for p in self.recent():
            for role, graph in (("direct", p.direct), ("adjacent", p.adjacent)):
                for n in graph.nodes:
                    nodes[n.key] = n
                    roles.setdefault(n.key, set()).add((p.turn, role))
                    if role == "direct" and n.key.section:
                        direct.add(n.key)
                for e in graph.edges:
                    edges[e] = e
                    edge_roles.setdefault(e, set()).add((p.turn, role))
        return Research(Graph(tuple(nodes[k] for k in sorted(nodes)), tuple(edges)),
                        tuple((k, tuple(sorted(roles[k]))) for k in sorted(roles)),
                        tuple((e, tuple(sorted(edge_roles[e]))) for e in edges),
                        tuple(sorted(direct)))

    def _save(self, **changes):
        p = replace(self.packets[-1], **changes)
        self._packets = self.packets[:-1] + (p,)
        return p

    def _stage(self, name, status, reason):
        self._save(stages=tuple(Stage(name, status, reason) if s.name == name else s
                               for s in self.packets[-1].stages))

    def _graphs(self, selected):
        graph = self.catalog.eligible_graph()
        cores = {Key(k.package, k.article) for k in selected}
        direct_keys = set(selected) | cores
        neighbors = set()
        for e in graph.edges:
            if e.kind == "membership":
                continue
            if e.subject in cores and e.object not in cores:
                neighbors.add(e.object)
            if e.object in cores and e.subject not in cores:
                neighbors.add(e.subject)
        adjacent_keys = cores | neighbors | {
            n.key for n in graph.nodes if n.key.section and
            Key(n.key.package, n.key.article) in neighbors}
        return graph.subset(direct_keys), graph.subset(adjacent_keys)

    def _project(self, stage, keys):
        p, policy = self.packets[-1], self.policy
        history = self.chat()[:-1]
        prefix = p.responses
        remaining = policy.max_context - len(p.query) - sum(
            len(c.query) + sum(len(r.mode) + len(r.text) + sum(map(len, r.citations))
                               for r in c.responses)
            for c in history) - sum(len(r.mode) + len(r.text) + sum(map(len, r.citations))
                                    for r in prefix)
        if remaining < 0:
            raise BudgetExceeded()
        nodes = {n.key: n for n in self.catalog.eligible_graph(
            apocrypha=stage == "Apocrypha").nodes}
        items, omitted = [], []
        for key in dict.fromkeys(keys):
            if key not in nodes or not key.section:
                raise MissingSource()
            n = nodes[key]
            handle = f"e{len(items) + 1}"
            overhead = len(n.title) + len(n.heading) + len(handle)
            if len(items) >= policy.max_items or remaining <= overhead:
                omitted.append(key)
                continue
            body = self.catalog.read(key)
            if not safe_text(body, max(len(body), 1)):
                raise MissingSource()
            length = min(len(body), policy.max_body, remaining - overhead)
            items.append(Evidence(handle, key, n.title, n.heading,
                                  body[:length], length < len(body)))
            remaining -= overhead + length
        request = Request(p.query, history, prefix, tuple(
            (e.handle, e.title, e.heading, e.text) for e in items))
        projection = Projection(stage, request, tuple(items), tuple(omitted))
        self._save(projections=p.projections + (projection,))
        return projection

    def _call(self, stage, projection, token):
        if token.cancelled:
            raise Cancelled()
        if self.recovery_required:
            raise RecoveryRequired()
        value = self.adapters.invoke(self.packets[-1].turn, stage, projection.request)
        if token.cancelled:  # Late results are not accepted.
            raise Cancelled()
        return value

    def _answer(self, stage, projection, token):
        value = self._call(stage, projection, token)
        handles = {e.handle for e in projection.evidence}
        if (not isinstance(value, Answer) or
                not safe_text(value.text, self.policy.max_response) or
                type(value.citations) is not tuple or
                any(type(h) is not str or h not in handles for h in value.citations) or
                len(set(value.citations)) != len(value.citations) or
                not judgment(value.sufficient) or not judgment(value.interpretation) or
                any(e.text.strip() in value.text for e in projection.evidence)):
            raise InvalidProposal()
        p = self.packets[-1]
        changes = {"responses": p.responses + (Response(stage, value.text, value.citations),)}
        if stage == "Scry":
            changes.update(sufficient=value.sufficient, interpretation=value.interpretation)
        self._save(**changes)

    def _speculation_reason(self):
        p = self.packets[-1]
        if not self.research().direct_sections:
            return False, "no_direct_research"
        if p.effective_sufficiency is False and p.interpretation is True:
            return True, "insufficient_interpretable"
        if p.hypothetical is True and self.policy.prefer_hypothetical:
            return True, "hypothetical_preference"
        if p.follow_up is True and self.policy.prefer_follow_up:
            return True, "follow_up_preference"
        return False, "no_positive_speculation_signal"

    def _oracle(self):
        research = self.research()
        if not research.graph.nodes:
            return (), "no_research_graph"
        graph = self.catalog.eligible_graph()
        cores = {Key(k.package, k.article) for k in research.direct_sections}
        # Undirected navigation only; stored graph edges remain directed.
        neighbors = {n.key: set() for n in graph.nodes if not n.key.section}
        for e in graph.edges:
            if e.kind != "membership" and e.subject != e.object:
                neighbors[e.subject].add(e.object)
                neighbors[e.object].add(e.subject)
        candidates = {}
        research_articles = {n.key for n in research.graph.nodes if not n.key.section}
        for candidate in research_articles - cores:
            links = neighbors.get(candidate, set()) & cores
            if links:
                score = sum((Fraction(1, max(1, len(neighbors[c]))) for c in links),
                            Fraction())
                candidates[candidate] = (len(links), score)
        ordered = sorted(candidates, key=lambda k: (-candidates[k][0], -candidates[k][1], k))
        return tuple(Suggestion(k, candidates[k][0], str(candidates[k][1]))
                     for k in ordered[:self.policy.oracle_limit]), (
                         "ranked_adjacent" if ordered else "no_adjacent_candidates")

    def run(self, query, token=None):
        if self._busy or not safe_text(query, self.policy.max_query):
            raise ValueError("busy or invalid query")
        token = token or Cancellation()
        self._busy = True
        self._packets += (Packet(len(self.packets) + 1, query, self.catalog.package,
                                 self.policy),)
        halted = self.recovery_required
        try:
            for stage in STAGES:
                if token.cancelled:
                    self._stage(stage, "cancelled", "cancellation_requested")
                    continue
                if halted and stage in MODEL_STAGES:
                    self._stage(stage, "skipped", "recovery_required" if
                                self.recovery_required else "upstream_failure")
                    continue
                self._stage(stage, "running", "entered")
                try:
                    reason = self._execute(stage, token)
                    # _execute may already have recorded a deliberate skip.
                    if next(s for s in self.packets[-1].stages if s.name == stage).status == "running":
                        self._stage(stage, "succeeded", reason)
                except Cancelled:
                    token.cancelled = True
                    self._stage(stage, "cancelled", "cancellation_requested")
                except Exception as error:
                    reason = {InvalidProposal: "invalid_proposal",
                              MissingSource: "unresolved_source",
                               BudgetExceeded: "context_budget",
                               ProviderFailure: "provider_failure",
                               SafetyFailure: "safety_failure",
                               RecoveryRequired: "recovery_required"}.get(
                                  type(error), "adapter_failure")
                    if isinstance(error, RecoveryRequired):
                        self.recovery_required = True
                    halted = True
                    self._stage(stage, "failed", reason)
            p = self.packets[-1]
            failed = any(s.status == "failed" for s in p.stages)
            blocked = any(s.reason == "recovery_required" for s in p.stages)
            status = ("cancelled" if token.cancelled else
                      ("partial" if p.responses else "failed") if failed or blocked else
                      "completed")
            return self._save(status=status)
        finally:
            self._busy = False

    def _skip(self, stage, reason):
        self._stage(stage, "skipped", reason)
        return reason

    def _execute(self, stage, token):
        p = self.packets[-1]
        if stage == "Dowsing":
            allowed = {n.key for n in self.catalog.eligible_graph().nodes if n.key.section}
            offered = tuple(dict.fromkeys(self.catalog.search.get(p.query, ())))
            if any(k.package != self.catalog.package or
                   k not in {n.key for n in self.catalog.graph.nodes} for k in offered):
                raise MissingSource()
            self._save(offers=tuple(k for k in offered if k in allowed))
            return "fixture_search" if self.packets[-1].offers else "no_offers"
        if stage == "Augury":
            if not p.offers:
                return self._skip(stage, "no_offers")
            projection = self._project(stage, p.offers)
            if not projection.evidence:
                return self._skip(stage, "no_fitting_offers")
            value = self._call(stage, projection, token)
            offered = {e.handle: e.source for e in projection.evidence}
            if (not isinstance(value, Selection) or type(value.handles) is not tuple or
                    len(value.handles) > self.policy.max_selected or
                    any(type(h) is not str or h not in offered for h in value.handles) or
                    len(set(value.handles)) != len(value.handles) or
                    not judgment(value.follow_up) or not judgment(value.hypothetical)):
                raise InvalidProposal()
            selected = tuple(offered[h] for h in value.handles)
            direct, adjacent = self._graphs(selected)
            self._save(selected=selected, direct=direct, adjacent=adjacent,
                       follow_up=value.follow_up, hypothetical=value.hypothetical)
            return "selection_validated" if selected else "empty_selection"
        if stage == "Scry":
            if not p.selected:
                return self._skip(stage, "no_selected_evidence")
            projection = self._project(stage, p.selected)
            if not projection.evidence:
                raise BudgetExceeded()
            self._answer(stage, projection, token)
            return "answer_validated"
        if stage == "Apocrypha":
            if not p.selected or p.sufficient is not True:
                return self._skip(stage, "requires_accepted_sufficient_scry")
            eligible = self.catalog.eligible_graph(apocrypha=True)
            keys = {n.key for n in eligible.nodes}
            core = {Key(k.package, k.article) for k in p.selected if k in keys}
            adjacent = set()
            for e in eligible.edges:
                if e.kind != "membership":
                    if e.subject in core and e.object not in core:
                        adjacent.add(e.object)
                    if e.object in core and e.subject not in core:
                        adjacent.add(e.subject)
            if len(adjacent) < self.policy.min_adjacent:
                return self._skip(stage, "eligible_connectivity_below_threshold")
            bodies = tuple(k for k in p.selected if k in keys) + tuple(sorted(
                n.key for n in eligible.nodes if n.key.section and
                Key(n.key.package, n.key.article) in adjacent))
            projection = self._project(stage, bodies)
            projected_articles = {Key(e.source.package, e.source.article) for e in projection.evidence}
            if not (projected_articles & core and projected_articles & adjacent):
                return self._skip(stage, "eligible_bodies_do_not_fit")
            self._answer(stage, projection, token)
            return "eligible_connectivity_met"
        if stage == "Speculate":
            run, reason = self._speculation_reason()
            if not run:
                return self._skip(stage, reason)
            projection = self._project(stage, self.research().direct_sections)
            if not projection.evidence:
                return self._skip(stage, "no_fitting_direct_research")
            self._answer(stage, projection, token)
            return reason
        suggestions, reason = self._oracle()
        self._save(suggestions=suggestions)
        if not self.research().graph.nodes:
            return self._skip(stage, reason)
        return reason
