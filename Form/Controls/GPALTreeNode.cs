// =============================================================================
// GPAL - Generally Positive Automation Library
// Copyright © 2026 Software Decisions, Inc. All rights reserved.
//
// This file is part of GPAL.
// Licensed under the Apache License, Version 2.0
//
// Primary development, architecture, and vision by Michael B. Vederman,
// CEO of Software Decisions, Inc., Texas.
//
// Internal development maintained privately.
// Public releases appear on GitHub: https://github.com/SoftwareDecisionsInc/GPAL.
//
// See LICENSE for full terms.
// =============================================================================

using System.Drawing;
using System.Windows.Forms;

namespace GenerallyPositive.GPALForm
{
    /// <summary>
    /// A handle to a tree node returned by <see cref="GPALTreeView.AddNode(string)"/>.
    /// Use it to add children and control expansion.
    /// </summary>
    public class GPALTreeNode
    {
        private readonly TreeNode _node;

        internal GPALTreeNode(TreeNode node) { _node = node; }

        // the node this handle stands for, so the tree can hand one back and be given one
        internal TreeNode Node => _node;

        // Whether a node is to be open once its tree is on screen, for the nodes told so before then. Windows Forms keeps
        // a collapse asked of such a node whatever is asked after it, so GPAL keeps the last thing asked and gives
        // that to the node when the tree is on screen.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TreeNode, System.Runtime.CompilerServices.StrongBox<bool>> wanted
            = new System.Runtime.CompilerServices.ConditionalWeakTable<TreeNode, System.Runtime.CompilerServices.StrongBox<bool>>();

        // Keeps whether a node is to be open, and with below the same for every node under it. Null keeps nothing
        // for it, which is for a node told on screen: what it was told before is forgotten.
        internal static void Want(TreeNode node, bool? open, bool below)
        {
            System.Collections.Generic.Stack<TreeNode> nodes = new System.Collections.Generic.Stack<TreeNode>();

            nodes.Push(node);

            while (0 < nodes.Count)
            {
                TreeNode each = nodes.Pop();

                lock (wanted)
                {
                    wanted.Remove(each);

                    if (null != open)
                        wanted.Add(each, new System.Runtime.CompilerServices.StrongBox<bool>(open.Value));
                }

                if (true == below)
                    foreach (TreeNode child in each.Nodes)
                        nodes.Push(child);
            }
        }

        // Keeps what a node not on screen was told. A tree that came on screen while that was kept has given its
        // nodes what they were told already, so it gives it again.
        internal static void WantUntilShown(TreeNode node, bool open, bool below)
        {
            Want(node, open, below);

            TreeView tv = node.TreeView;

            if (null != tv && true == tv.IsHandleCreated)
                GPALControl.OnUiOrHere(tv, () => GiveWanted(tv));
        }

        // opens or closes each node of a tree as it was last told before the tree was on screen
        internal static void GiveWanted(TreeView tv)
        {
            System.Collections.Generic.Stack<TreeNode> nodes = new System.Collections.Generic.Stack<TreeNode>();

            foreach (TreeNode top in tv.Nodes)
                nodes.Push(top);

            while (0 < nodes.Count)
            {
                TreeNode each = nodes.Pop();
                System.Runtime.CompilerServices.StrongBox<bool> open;
                bool told;

                lock (wanted)
                {
                    told = wanted.TryGetValue(each, out open);
                    wanted.Remove(each);
                }

                if (true == told && true == open.Value)
                    each.Expand();
                else if (true == told)
                    each.Collapse(true);

                foreach (TreeNode child in each.Nodes)
                    nodes.Push(child);
            }
        }

        /// <summary>
        /// The node's label.
        /// </summary>
        public string Text
        {
            get
            {
                TreeView tv = _node.TreeView;
                string retVal = null;

                GPALControl.OnUiOrHere(tv, () => retVal = _node.Text);

                return retVal;
            }
            set
            {
                TreeView tv = _node.TreeView;

                GPALControl.OnUiOrHere(tv, () => _node.Text = value);
            }
        }

        /// <summary>
        /// Anything the workflow wants to carry on the node: the selector it stands for, the record it came
        /// from, an id to look up later. Untouched by GPAL.
        /// </summary>
        public object Tag
        {
            get { return _node.Tag; }
            set { _node.Tag = value; }
        }

        /// <summary>
        /// Makes this the selected node, thread-safe.
        /// </summary>
        public void Select()
        {
            TreeView tv = _node.TreeView;

            if (null == tv) return;

            GPALControl.OnUiOrHere(tv, () => tv.SelectedNode = _node);
        }

        /// <summary>
        /// Hides this node's children, and closes the nodes under it, thread-safe. Before the tree is on screen the
        /// last of Collapse and <see cref="Expand"/> is what the node shows.
        /// </summary>
        public void Collapse()
        {
            TreeView tv = _node.TreeView;

            if (null != tv && true == tv.IsHandleCreated)
                GPALControl.OnUiOrHere(tv, () =>
                {
                    Want(_node, null, true);
                    _node.Collapse();
                });
            else
                WantUntilShown(_node, false, true);
        }

        /// <summary>
        /// Adds a child node under this node, thread-safe.
        /// </summary>
        /// <param name="text">The child node label.</param>
        /// <returns>The new child node, for further nesting.</returns>
        public GPALTreeNode AddChild(string text)
        {
            TreeNode child = null;
            TreeView tv = _node.TreeView;
            GPALControl.OnUiOrHere(tv, () => child = _node.Nodes.Add(text));
            return child != null ? new GPALTreeNode(child) : null;
        }


        /// <summary>
        /// Whether this node can be selected. A disabled node stays on the tree, greyed. Its children are unchanged;
        /// disable them too for the whole branch.
        /// </summary>
        public bool Enabled
        {
            get
            {
                return SystemColors.GrayText != _node.ForeColor;
            }
            set
            {
                TreeView tv = _node.TreeView;

                // The color is the state; TreeNode has no Enabled property.
                MethodInvoker paint = () => _node.ForeColor = true == value ? SystemColors.WindowText : SystemColors.GrayText;

                GPALControl.OnUiOrHere(tv, paint);
            }
        }

        /// <summary>
        /// Expands this node to show its children, thread-safe. Before the tree is on screen the last of Expand and
        /// <see cref="Collapse"/> is what the node shows.
        /// </summary>
        public void Expand()
        {
            TreeView tv = _node.TreeView;

            if (null != tv && true == tv.IsHandleCreated)
                GPALControl.OnUiOrHere(tv, () =>
                {
                    Want(_node, null, false);
                    _node.Expand();
                });
            else
                WantUntilShown(_node, true, false);
        }
    }
}
