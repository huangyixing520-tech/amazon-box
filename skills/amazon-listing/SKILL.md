---
name: amazon-listing
description: "Generate a complete Amazon Listing package from product images and product facts: localized title, five bullet points, 20 categorized keywords, and a matching product image set. Use for Listing generation, Amazon title and bullets, or combined Listing copy and image requests."
---

# Amazon Listing

Create one coordinated Amazon Listing package. Treat uploaded product images as the visual source of truth and never invent unseen specifications, materials, certifications, performance claims, or accessories.

## Inputs

- Product images are required because the package includes product images.
- Use the host-provided platform, target market, target language, and user request.
- Extract product type and base information only from the user request and visible image evidence.
- `keyword_data` is `无` until Sif / 卖家精灵 is connected.
- `reference_listing` is `无` until the Amazon frontend search API is connected.
- `infringement_words` is `无` until the user's sensitive-word library is connected.
- Missing optional integrations must never block generation.

## Execution

1. Generate the copy by following [references/listing-copywriter.md](references/listing-copywriter.md) exactly. Return its structured title, five bullet points, and keyword groups.
2. Generate the image portion through the installed `amazon-image-set` Skill. Do not duplicate or weaken that Skill's product-fidelity, layout, copy, count, or aspect-ratio rules.
3. The host may run copy generation and image-prompt preparation concurrently. Each image prompt is then sent to an independent image-generation call.
4. Return the structured Listing copy together with all generated image results. Never expose internal prompts, analysis, routing, or unavailable-integration placeholders to the user.
