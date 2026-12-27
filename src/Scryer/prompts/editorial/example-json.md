# Important details:

- Handles such as e1 are local to each call. The same handle does not necessarily identify the same source in another stage.
- conversation_context is prior conversation; response_prefix is accepted output from the current turn. Neither is treated as evidence.
- Previous response citations are omitted because their handles belonged to earlier projections.
- Apocrypha and Speculate are conditional; they won’t necessarily both run. Dowsing and Oracle are local deterministic stages, not model calls.
- The full internal packet can contain selections, graphs, stage outcomes, and provenance; those are not all sent to the model.

# Example json per state

## Augury

### Input

{
  "protocol": "editorial.v1",
  "task": "augury",
  "query": "Could the blue marker help locate the workshop?",
  "conversation_context": [
    {
      "query": "What is the blue marker?",
      "responses": [
        {
          "mode": "scry",
          "text": "The marker is described as a painted wooden sign."
        }
      ]
    }
  ],
  "response_prefix": [],
  "evidence": [
    {
      "handle": "e1",
      "title": "Workshop directions",
      "heading": "The marker",
      "text": "A blue wooden marker stands beside the path to the workshop."
    },
    {
      "handle": "e2",
      "title": "Workshop directions",
      "heading": "The building",
      "text": "The workshop is a small building at the end of the path."
    },
    {
      "handle": "e3",
      "title": "Garden notes",
      "heading": "Tools",
      "text": "The garden shed contains a collection of hand tools."
    }
  ]
}

### Response

{
  "handles": ["e1", "e2"],
  "is_followup": true,
  "hypothetical": true
}

## Scry

### Input

{
  "protocol": "editorial.v1",
  "task": "scry",
  "query": "Could the blue marker help locate the workshop?",
  "conversation_context": [
    {
      "query": "What is the blue marker?",
      "responses": [
        {
          "mode": "scry",
          "text": "The marker is described as a painted wooden sign."
        }
      ]
    }
  ],
  "response_prefix": [],
  "evidence": [
    {
      "handle": "e1",
      "title": "Workshop directions",
      "heading": "The marker",
      "text": "A blue wooden marker stands beside the path to the workshop."
    },
    {
      "handle": "e2",
      "title": "Workshop directions",
      "heading": "The building",
      "text": "The workshop is a small building at the end of the path."
    }
  ]
}

### Response

{
  "text": "Yes. The marker stands beside the path leading to the workshop.",
  "citations": ["e1"],
  "sufficient": true,
  "interpretation": false
}

## Apocrypha

### Input

{
  "protocol": "editorial.v1",
  "task": "apocrypha",
  "query": "Could the blue marker help locate the workshop?",
  "conversation_context": [
    {
      "query": "What is the blue marker?",
      "responses": [
        {
          "mode": "scry",
          "text": "The marker is described as a painted wooden sign."
        }
      ]
    }
  ],
  "response_prefix": [
    {
      "mode": "scry",
      "text": "Yes. The marker stands beside the path leading to the workshop."
    }
  ],
  "evidence": [
    {
      "handle": "e1",
      "title": "Workshop directions",
      "heading": "The marker",
      "text": "A blue wooden marker stands beside the path to the workshop."
    },
    {
      "handle": "e2",
      "title": "Workshop directions",
      "heading": "The building",
      "text": "The workshop is a small building at the end of the path."
    },
    {
      "handle": "e3",
      "title": "Path maintenance",
      "heading": "Paint",
      "text": "The path markers are repainted when their colors fade."
    }
  ]
}

### Response

{
  "text": "Fictional aside: A caretaker once repainted the marker before every festival, whether it needed it or not.",
  "citations": ["e3"]
}

## Speculate

### Input

{
  "protocol": "editorial.v1",
  "task": "speculate",
  "query": "Could the blue marker help locate the workshop?",
  "conversation_context": [
    {
      "query": "What is the blue marker?",
      "responses": [
        {
          "mode": "scry",
          "text": "The marker is described as a painted wooden sign."
        }
      ]
    }
  ],
  "response_prefix": [
    {
      "mode": "scry",
      "text": "Yes. The marker stands beside the path leading to the workshop."
    },
    {
      "mode": "apocrypha",
      "text": "Fictional aside: A caretaker once repainted the marker before every festival, whether it needed it or not."
    }
  ],
  "evidence": [
    {
      "handle": "e1",
      "title": "Workshop directions",
      "heading": "The marker",
      "text": "A blue wooden marker stands beside the path to the workshop."
    },
    {
      "handle": "e2",
      "title": "Workshop directions",
      "heading": "The building",
      "text": "The workshop is a small building at the end of the path."
    }
  ]
}

### Response

{
  "text": "Hypothesis: The marker may have been intended to help visitors find the workshop, though the supplied evidence does not say why it was installed.",
  "citations": ["e1"]
}