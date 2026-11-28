# graded-english-distill

[日本語](README_JP.md)

Makes training conversations for a chat model that speaks only graded English, and keeps the recipe for the model.
The words it may use are NGSL 1.2, the CEFR-J Wordlist up to B1, and nouns. The word lists are in [graded-english-vocabulary](https://github.com/solitarywalker/graded-english-vocabulary).

## How the conversations are made

Two LLMs talk through [llama.cpp](https://github.com/ggml-org/llama.cpp)'s `llama-server`.

- **The learner** speaks first, bringing up a topic from `prompts/topics-train.txt`, and then replies to the teacher in one or two short sentences.
  It follows `prompts/learner.txt` (an adult learning English who knows only easy words). Its country, life, and relation to the teacher
  are not set, so that the conversations fit any user.
- **The teacher** replies with `prompts/teacher.txt` as its system prompt. The prompt asks only for simple English and short sentences.
  Everything else (reply length, format, persona) is left to the model, so only the vocabulary changes.

The teacher's reply is checked word by word while it streams. When a word is outside the range, the reply goes back and the model
writes on from there (`RewindingGenerator`):

1. The first time a clause (the text after the last `. , ? ! : ;`) fails, the reply goes back to just before the word.
2. The second time, it goes back to the start of the clause.
3. The third time, the reply is thrown away and started again with another seed, because a fresh reply often says it another way.

A reply is started at most 3 times. On the last start, the third failure keeps the word instead, and the rest of the clause is not checked,
so that every reply ends. The kept words are recorded in `remainingWords`, and the conversation is cut before that reply for training.

The words the learner has said are allowed in the teacher's replies, because rewording the learner's own words makes the conversation odd.

The word check (`WordChecker`) allows the following (all the lists are in graded-english-vocabulary):

- NGSL 1.2 headwords and their listed forms,
- CEFR-J A1 to B1 words, with inflected forms matched by their lemma,
- nouns, proper nouns, and interjections, except the nouns in `excluded_nouns.csv` (nouns related to harder verbs, adjectives, or adverbs),
- adjectives of countries and regions in `country_adjectives.txt` (Chinese, Kenyan, English), as written with a capital,
- the words in `allowed_words.txt` (fixes for wrong guesses by the part-of-speech tagger).

Parts of speech and lemmas come from [Catalyst](https://github.com/curiosity-ai/catalyst). Bold marks (`**`) are turned into spaces
before tagging, and a word Catalyst tags as "other" (X) is taken as a proper noun when it starts with a capital, because Catalyst misreads
names in bold or at the start of a list item.

## Training

The system prompt is used only to make the conversations. Training uses the conversation alone: the earlier messages as input,
and each teacher reply as the answer. A model trained that way speaks within the range without being told to,
including when users give it their own system prompt.

`training/` holds the steps. They train Gemma 4 E4B with LoRA on a 16 GB GPU and convert it to `.litertlm` for LiteRT-LM.

```sh
cd training
./setup.sh                                  # the conversion venv (work/venv); on NixOS, also the FHS environment
./setup-train.sh                            # the training venv (work/train-venv)
./fetch.sh <the official gemma-4-E4B-it.litertlm>  # the original weights and the metadata of the official model
./train.sh stage1 ../out                    # work/hf-stage1: prepare.py, train.py (LoRA), merge.py
./convert.sh work/hf-stage1 work/out-stage1 # work/out-stage1/model.litertlm (about 15 minutes, needs swap)
```

- `prepare.py` turns each conversation into one line of messages with no system prompt. It cuts the conversation before
  the first reply that still has words outside the range (`remainingWords`).
- `train.py` loads E4B in 4 bits with Unsloth and trains only the replies. `merge.py` merges the LoRA into the unquantized weights.
- `convert.sh` exports the weights unquantized, quantizes them with `gemma4_mixed48_hr` of ai-edge-quantizer (4-bit channelwise
  with Hadamard rotation, 8 bits for the per-layer embeddings), and sets the activations to fp16 as in the official model.

## Topics

| File | Topics | Use |
| --- | --- | --- |
| `prompts/topics-train.txt` | 300: 20 for each of the 14 themes of the Threshold Level listed in CEFR (section 4.2), and 20 for the occupational domain | Training |
| `prompts/topics-cefr-heldout.txt` | 30: 2 more for each of the same 15 groups | Measuring the trained model on new topics inside the CEFR themes |
| `prompts/topics-ddc.txt` | 30: 3 for each of the ten main classes of the Dewey Decimal Classification | Measuring it on topics outside the CEFR themes |

Training uses only the CEFR themes, and the two held-out sets show whether the model keeps to easy words on topics it has not seen,
inside and outside those themes. However wide the training topics are, many topics fall outside them.

## Measuring

To measure a model, serve it as the teacher with `llama-server` and add `--measure`: the teacher gets no system prompt,
its replies are made in one go without going back, and their words outside the range are only counted (`remainingWords`).
Run it for the original and the trained model on both held-out sets, and compare them with `training/report.py`.

```sh
dotnet run --project src/GradedEnglish.Distill -- --teacher-url http://127.0.0.1:8090/ --learner-url http://127.0.0.1:8091/ \
  --measure --topics prompts/topics-ddc.txt --output measure/trained-ddc
python3 training/report.py measure/original-ddc measure/trained-ddc
```

`training/gguf.sh` converts Hugging Face weights to a Q4_0 GGUF with `convert_hf_to_gguf.py` of llama.cpp.
Convert both the original and the trained weights with it, so that they are quantized in the same way
(the ggml-org GGUF of the original model keeps other tensors in Q8_0).

## Requirements

- .NET 10 SDK
- llama.cpp `llama-server`
- A teacher model and a learner model in GGUF. So far: the teacher is Gemma 4 26B-A4B (`ggml-org/gemma-4-26B-A4B-it-GGUF`, Q4_0),
  and the learner is Gemma 4 E4B (`ggml-org/gemma-4-E4B-it-GGUF`, Q4_0).

## Usage

Fetch the vocabulary data (checked against the SHA-256 in `vocabulary-files.txt`):

```sh
./fetch-vocabulary.sh
```

Start the teacher and the learner. On a 16 GB GPU, for example:

```sh
llama-server -m gemma-4-26B-A4B-it-Q4_0.gguf -ngl 99 --n-cpu-moe 6 -c 36864 -np 3 --jinja --port 8090
llama-server -m gemma-4-E4B-it-Q4_0.gguf --device none -ngl 0 -c 49152 -np 3 --jinja --port 8091
```

Make the conversations:

```sh
dotnet run --project src/GradedEnglish.Distill -- --teacher-url http://127.0.0.1:8090/ --learner-url http://127.0.0.1:8091/
```

| Option | Default | Meaning |
| --- | --- | --- |
| `--teacher-url` | (required) | The teacher's `llama-server`. |
| `--learner-url` | the teacher's | The learner's `llama-server`. |
| `--seed` | 1 | The seed of the first conversation. Conversation *i* (from 0) uses seed + *i*. |
| `--count` | the number of topics | How many conversations to make. Conversation *i* takes topic *i*, going round the topics. |
| `--turns` | 20 | Learner messages per conversation, each followed by a teacher reply. |
| `--parallel` | 3 | Conversations made at the same time. Match it to `-np` of `llama-server`. |
| `--output` | `out` | Where `<seed>.json` is written. A conversation already there is skipped. |
| `--teacher-prompt`, `--learner-prompt`, `--topics` | `prompts/…` | The prompts and topics. |
| `--data` | `data` | Where `fetch-vocabulary.sh` put the vocabulary data. |

Each `<seed>.json` holds the seed, the topic, the teacher's system prompt, and the messages. A teacher message also has
`rejectedWords` (the words that made it go back, over all starts), `remainingWords`, `seconds`, and `attempts` (how many times it was started). A learner message has `kind`
(`topic` for the first message, `reply` after that).

## Tests

```sh
dotnet test
```

The tests read the vocabulary data, so run `./fetch-vocabulary.sh` first.

## Data and licenses

The code is under the MIT License (`LICENSE`).

The vocabulary data is not in this repository. `fetch-vocabulary.sh` downloads it from a tagged version of
[graded-english-vocabulary](https://github.com/solitarywalker/graded-english-vocabulary).
That repository also has the program and the sources that make `excluded_nouns.csv` and `country_adjectives.txt`.

- NGSL 1.2 (Browne, C., Culligan, B., & Phillips, J.): CC BY-SA 4.0.
- The CEFR-J Wordlist Version 1.5 (compiled by Yukio Tono, Tokyo University of Foreign Studies): under its own terms.
  See the README of graded-english-vocabulary.
- `excluded_nouns.csv` and `allowed_words.txt`: CC BY-SA 4.0.
- `country_adjectives.txt`: CC BY-SA 4.0, made from the table of the English Wikipedia article
  "List of adjectival and demonymic forms for countries and nations" (revision 1384750644, by Wikipedia contributors).
- Catalyst and its English model: MIT License.

## AI-generated code

The code, scripts, prompts, and README files in this repository were written with [Claude Code](https://claude.com/claude-code).
Commits written that way carry a `Co-Authored-By: Claude` line.
