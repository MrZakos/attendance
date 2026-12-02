const noComments = {
  meta: {
    type: "suggestion",
    docs: {
      description:
        "Names and tests carry the meaning in this repository, so source files hold no comments.",
    },
    messages: {
      comment: "Remove this comment; say it with a name, a type or a test instead.",
    },
    schema: [],
  },
  create(context) {
    return {
      Program() {
        for (const comment of context.sourceCode.getAllComments()) {
          context.report({ loc: comment.loc, messageId: "comment" });
        }
      },
    };
  },
};

export default {
  meta: { name: "attendance" },
  rules: { "no-comments": noComments },
};
